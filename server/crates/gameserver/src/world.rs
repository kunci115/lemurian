//! Authoritative world state. Single owner (the tick task): no locks.
//!
//! Complexity (P players, M mobs, K visible neighbours, Q active quests):
//!   handle(*)          O(1)  (+ O(Q) on kill, O(M) for a line skill)
//!   tick()             O(P + M*K_near)  (mob aggro scans 9 grid cells, every 4th tick per idle mob)
//!   snapshot_for(i)    O(K log K)   K = entities in the 3x3 cells around the player
//!   all snapshots      O(P * K)
//! Every snapshot is capped to VIEW_* entities so it always fits one UDP packet. Clients get 10 updates a second
//! (staggered), a full keyframe every 3 s, and in between only the entries that changed (`SnapshotDelta`).

use crate::quest::{self, Event, QuestState};
use content::gear::{self, EQUIP_SLOTS};
use content::story::{self, NODE_BASE, NPC_BASE};
use content::zone::{self, MobDef, ZoneDef};
use content::{attune, spirit, Kind, Race};
use ledger::{Currency, Ledger, MemLedger};
use protocol::*;
use std::{collections::HashMap, net::SocketAddr};

pub const SPEED: f32 = 5.5; // units/sec, server-owned; client cannot change it
pub const MAP_HALF: f32 = 100.0;
/// How far past a pit boss's arena a blow or an active participant may still be while counting as "inside".
pub const ARENA_SLACK: f32 = 8.0;
/// Bare-handed basic attack; weapons override it (`content::gear::basic_attack`).
/// A persisted character is saved about once a minute and when it leaves.
pub const SAVE_INTERVAL_TICKS: u64 = TICK_HZ * 60;
pub const MOB_BASE: u32 = 1_000_000; // mob id = MOB_BASE + 1 + index (O(1) lookup)

pub const MAX_PLAYERS: usize = 1200;
pub const IDLE_TICKS: u64 = TICK_HZ * 20;
pub const BUCKET_MAX: f32 = 120.0; // burst
pub const BUCKET_REFILL: f32 = 3.0; // per tick = 60 msgs/s
pub const HELLOS_PER_TICK: u32 = 50; // global join-flood guard

pub const CELL: f32 = 32.0;
pub const GRID_N: usize = 7; // ceil(2*MAP_HALF / CELL)
pub const VIEW_PLAYERS: usize = 18; // each player also carries 7 look bytes
/// A bag holds 25 slots (5 x 5); a character owns 1 to 5 bags (more are bought from NPCs).
pub const BAG_SLOTS: usize = 25;
pub const MAX_BAGS: u8 = 5;
#[cfg(test)]
pub const INVENTORY_MAX: usize = BAG_SLOTS * MAX_BAGS as usize;
/// FP: 100 at level 1, +4 per level (the one pool for every job).
pub const FP_PER_LEVEL: u32 = 4;
pub const ENERGY_MAX: f32 = 100.0;
pub const RUN_MULT: f32 = 1.55;
pub const RUN_COST: f32 = 12.0; // per second
pub const ENERGY_REGEN_STAND: f32 = 10.0;
pub const ENERGY_REGEN_WALK: f32 = 4.0;
pub const EXHAUST_RECOVER: f32 = 25.0;
/// A potion of one kind (hp, fp, energy) can be used again after this long.
pub const POTION_COOLDOWN_TICKS: u64 = TICK_HZ * 4;
/// One zone chat message per second; faster sends are dropped without an error.
pub const CHAT_COOLDOWN_TICKS: u64 = TICK_HZ;
pub const INVENTORY_CHUNK: usize = 5; // items per datagram: names and descriptions are long
pub const VIEW_MOBS: usize = 30;

pub const INTERACT_RANGE: f32 = 5.5;
/// Player trading: at most 8 pieces a side, opened within arm's reach; walking past twice that or dying closes it.
pub const TRADE_SLOTS: usize = 8;
pub const TRADE_RANGE: f32 = 3.0;
pub const TRADE_LEAVE_RANGE: f32 = 6.0;
pub const INVITE_TICKS: u64 = TICK_HZ * 20;
pub const TRADE_TICKS: u64 = TICK_HZ * 180;
/// Party (docs/design/party.md): four is the slice's whole group, and kill credit carries this far — a member
/// fighting at the far end of a camp still earns the kill, one across the zone does not.
pub const PARTY_MAX: usize = 4;
pub const PARTY_SHARE_RANGE: f32 = 40.0;
pub const PARTY_INVITE_TICKS: u64 = TICK_HZ * 20;
/// Attunement is deliberate: one attempt per two seconds per character (the tick handler owns the timer).
pub const ATTUNE_COOLDOWN_TICKS: u64 = TICK_HZ * 2;
pub const NODE_RANGE: f32 = 3.5;
pub const RESPAWN_TICKS: u64 = TICK_HZ * 3;
pub const COMBAT_REST_TICKS: u64 = TICK_HZ * 5;
pub const LINE_WIDTH: f32 = 1.8;
pub const LINE_MAX_TARGETS: usize = 4;
pub const OVERCLOCK_TICKS: u64 = TICK_HZ * 8;
pub const BOSS_ENRAGE_TICKS: u64 = TICK_HZ * 90;
pub const TURRET_BASE: u32 = 5_000_000; // entity id = TURRET_BASE + n, shown to clients as mob kind 100
pub const FX_BASE: u32 = 6_000_000; // ground zones, shown as mob kind 101
pub const KIND_TURRET: u16 = 100;
pub const KIND_ZONE: u16 = 101;
pub const VIEW_FX: usize = 6; // of VIEW_MOBS, reserved for turrets and zones
pub const PULSE_EVERY_TICKS: u64 = TICK_HZ * 20;
pub const PULSE_WARN_TICKS: u64 = TICK_HZ * 3;
/// The pit pulse reaches this far past the arena edge, so running out of the ring is not a free escape.
pub const PULSE_REACH_SLACK: f32 = 10.0;
/// Vein mining: a quiet node can be channelled for one grain, then rests for a minute.
pub const MINE_SECS: u8 = 10;
pub const NODE_COOLDOWN_TICKS: u64 = TICK_HZ * 60;
/// Per-account daily ceiling on mined grain (the Pande's stock and mob drops are not counted).
pub const GRAIN_DAY_CAP: u16 = 20;
/// Ledger arrays indexed by people. Sized to the enum's variant count; appending a people forces a compile error.
pub const RACE_SLOTS: usize = 2;

/// Compiler-checked slot for a people in fixed-size arrays: adding a people breaks the match until this grows.
fn race_slot(race: Race) -> usize {
    match race {
        Race::Atlantean => 0,
        Race::Garudhar => 1,
    }
}

/// One player's contribution to a mob, for pit scaling, loot shares and quest credit.
#[derive(Clone, Copy, Debug)]
struct DamageEntry {
    id: u32,
    race: Race,
    damage: u64,
    hits: u32,
    last_tick: u64,
}

struct Mob {
    id: u32,
    kind: u16,
    def: &'static MobDef,
    x: f32,
    y: f32,
    home: (f32, f32),
    hp: u32,
    /// Effective maximum: `def.hp` for normal mobs, scaled per participant for pit bosses.
    max_hp: u32,
    respawn_at: Option<u64>,
    target: Option<u32>, // player id
    next_attack: u64,
    state: u8,
    /// Damage ledger. One entry per player who hurt this mob, in first-hit order; a pit boss keeps every
    /// contributor (the old `Vec<u32>` capped at eight, which is why the ledger is separate).
    ledger: Vec<DamageEntry>,
    /// Damage per people, kept after a player leaves so the loot pool still ranks their people.
    race_damage: [u64; RACE_SLOTS],
    /// Players counted toward HP scaling on the last recount.
    participants: u32,
    /// Next tick on which the participant count is recounted (staggered by mob id, once a second).
    recount_at: u64,
    phase: u8,
    enrage_at: u64,
    /// Dormant boss add: only exists while its boss is in phase 2+. Never respawns on its own.
    add: bool,
    /// Dormant forge wave: woken by the Cold Hearth channel, never respawns on its own.
    wave: bool,
    burn: Option<Burn>,
    tether_until: u64,
    taunt: Option<(u32, u64)>, // (player id, until)
    pulse_at: u64,
    pulse_warned: bool,
}

#[derive(Clone, Copy)]
struct Burn {
    owner: u32,
    until: u64,
    next: u64,
    dmg: u32,
}

/// The one spirit bound beside the eleven worn slots. The mustika item stays in the bag; this is only the
/// relationship. `ready` and `rest_at` are tick counters and are not saved.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct SpiritSlot {
    pub vessel: u32,
    pub bond: u8,
    pub strain: u8,
    pub bound: bool,
    /// Bara's direct-hit counter.
    pub counter: u8,
    /// Next tick the Dwadasa ward may intercede.
    pub ready: u64,
    /// Next tick one strain clears while out of combat.
    pub rest_at: u64,
}

struct Fx {
    id: u32,
    owner: u32,
    x: f32,
    y: f32,
    radius: f32,
    until: u64,
    next: u64,
    every: u64,
    dmg: u32,
}

struct Turret {
    id: u32,
    owner: u32,
    x: f32,
    y: f32,
    until: u64,
    next: u64,
    every: u64,
    dmg: u32,
    reach: f32,
}

#[derive(Clone, Copy)]
struct Repair {
    caster: u32,
    cx: f32,
    cy: f32,
    until: u64,
    next: u64,
    pct: u32,
}

struct Channel {
    node: u16,
    end: u64,
    /// A mining channel rather than a quest step: completion draws grain instead of advancing a quest.
    mine: bool,
}

/// One bag slot: an item id, how many, and the grade attunement has taught it. Gear never stacks, so a grade per
/// slot is exact; consumables always hold grade 0.
///
/// `uid` is the per-character instance id, unique and never 0. The definition `id` says what the piece is; the uid
/// says which piece it is, so two swords of one definition keep their own grade through equip, sell, attune, save
/// and trade. A stack keeps its uid while it exists; a split mints a new one. See `docs/design/item-instances.md`.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct ItemStack {
    pub id: u32,
    pub count: u32,
    pub grade: u8,
    pub uid: u32,
}

pub struct Player {
    pub id: u32,
    /// Display name from Hello; cosmetic only, shown over the head of other players.
    pub name: String,
    addr: SocketAddr,
    x: f32,
    y: f32,
    dir: (f32, f32),
    last_seq: u32,
    class: u16,
    race: Race,
    pub level: u32,
    xp: u32,
    hp: u32,
    resource: u32,
    /// Index = `content::slot(id)` (1..=12); slot 0 = basic attack. Jamu has its own timer. No heap, O(1).
    cooldowns: [u64; 16],
    active: Vec<QuestState>,
    done: Vec<u16>,
    pub flags: Vec<&'static str>,
    items: Vec<ItemStack>,
    /// Monotonic instance-id counter for bag entries; never handed out twice, never 0.
    next_uid: u32,
    /// Worn item ids by slot (see `content::gear`), 0 = empty. Only worn items give bonuses.
    equipment: [u32; EQUIP_SLOTS],
    /// Instance id of the bag entry worn in each slot, parallel to `equipment`; 0 = empty. This is how the server
    /// tells two copies of one definition apart: stats keep reading `equipment`, identity reads this.
    equip_uid: [u32; EQUIP_SLOTS],
    /// Grade of the piece worn in each slot, in the same order as `equipment`. Attuning a worn piece raises this,
    /// never the bag entry, so the two copies of an id can hold different grades.
    equip_grades: [u8; EQUIP_SLOTS],
    /// Cached visible look: head, upper, lower, gloves, boots, weapon, shield.
    look: [u8; 7],
    /// Max HP for snapshots, refreshed once per tick (recomputing it per observer is the hot path at scale).
    view_max_hp: u16,
    /// Weapon mastery points per weapon type (`content::gear::WT_*`), earned by kills made with that weapon type.
    mastery: [u32; gear::WT_COUNT],
    /// Stance: relaxed hides the weapon and shield for everyone who sees this player.
    relaxed: bool,
    /// Chosen appearance (gender, skin, hair colour, eye colour, height, build), see `protocol::PlayerState::app`.
    app: [u8; 7],
    /// Client-held character token (0 = not persisted).
    token: u64,
    tokens: f32,
    last_seen: u64,
    /// Next tick this character may speak in zone chat.
    chat_next: u64,
    dead_until: Option<u64>,
    last_hurt: u64,
    /// Next tick this player may be told again that they stand outside a pit boss's arena (notice rate limit).
    arena_warn_at: u64,
    /// Unlucky pit kills in a row, for the bad-luck rare: session only, never persisted.
    pit_luck: u16,
    channel: Option<Channel>,
    overclock_until: u64,
    penalty_casts: u8,
    talking: Option<u16>,
    sent: (u32, u32, u8, u32, u8, u8),
    /// Bags owned (1..=5), 25 slots each.
    bags: u8,
    /// Successful uses of each skill by slot (see `content::slot`), which decide the skill rank.
    skill_uses: [u32; 16],
    /// Next tick Jamu may be drunk again (it shares no slot with the base-job skills).
    jamu_ready: u64,
    /// Level Up Job: tier 1 to 3, the style (weapon type) chosen at tier 2, and kills of fitting monsters toward the next Trial of the Road.
    job_tier: u8,
    job_branch: u8,
    road_kills: u32,
    /// Ticks spent standing in a portal ring (one second sends you through) and the tick before which portals ignore you (arrival).
    portal_ticks: u32,
    portal_lock_until: u64,
    /// The money. Changes only through `mint_kepeng` and `burn_kepeng`, which keep the journal totals.
    kepeng: u64,
    /// The Penjaga slot, if the character has ever bound its people's mustika.
    spirit: Option<SpiritSlot>,
    /// Bond gained from kills today (day number and amount), per account like the mining tally.
    spirit_day: (u32, u16),
    /// `day_number() / 7` of the last weekly rite.
    spirit_week: u32,
    energy: f32,
    running: bool,
    /// Out of energy: forced to walk until 25 is regenerated.
    exhausted: bool,
    /// Next tick a potion of kind (hp, fp, energy) may be used.
    potion_cd: [u64; 3],
    speed_until: u64,
    shield: (u32, u64),
    link: Option<(u32, u64)>, // (caster id, until): 30% of damage goes to the caster
    repair: Option<Repair>,
    /// What this client was last sent, so a tick can carry only what changed. Kept as short vectors: the
    /// view is at most `VIEW_PLAYERS` + `VIEW_MOBS` entries, where a linear id scan beats hashing and the
    /// hot path stays allocation-free.
    seen_p: Vec<protocol::PlayerState>,
    seen_m: Vec<protocol::MobState>,
    /// Tick at which this client gets a full snapshot again; a dropped delta is repaired there. 0 = next tick.
    keyframe_at: u64,
    /// Party id (`World::parties` index + 1); 0 = not in a party. Session state, never saved.
    party: u32,
    /// Next tick the Pande will attempt another attunement for this character (not saved).
    attune_ready: u64,
}

/// Display names are cosmetic: trim, drop control characters, cap at 16 characters; an empty name becomes "Sailor".
fn clean_name(name: &str) -> String {
    let s: String = name.trim().chars().filter(|c| !c.is_control()).take(16).collect();
    if s.is_empty() { "Sailor".into() } else { s }
}

/// Chat text is cosmetic too: trim it and drop control characters, cap at 120 characters. Empty text is not sent.
fn clean_chat(text: &str) -> String {
    text.trim().chars().filter(|c| !c.is_control()).take(120).collect()
}

impl Player {
    /// The worn pieces with their attunement grades, in slot order.
    fn worn(&self) -> impl Iterator<Item = (&'static story::ItemDef, u8)> + '_ {
        self.equipment
            .iter()
            .zip(self.equip_grades.iter())
            .filter(|(&id, _)| id != 0)
            .filter_map(|(&id, &g)| story::item(id).map(|d| (d, g)))
    }
    /// Mint a new bag entry and return its uid. Every path that puts an item into the bag goes through here, so no
    /// entry can exist without an identity. Counters are per character and never reused; uid 0 is "none".
    fn push_item(&mut self, id: u32, count: u32, grade: u8) -> u32 {
        self.next_uid = self.next_uid.wrapping_add(1);
        if self.next_uid == 0 {
            self.next_uid = 1;
        }
        let uid = self.next_uid;
        self.push_item_as(id, count, grade, uid);
        uid
    }
    /// Push a bag entry with a known uid (save restore only). Keeps `next_uid` above every restored uid so new
    /// entries can never collide with an old one.
    fn push_item_as(&mut self, id: u32, count: u32, grade: u8, uid: u32) {
        self.items.push(ItemStack { id, count, grade, uid });
        self.next_uid = self.next_uid.max(uid);
    }
    /// Index of the bag entry with this uid. The only way uid → index: resolve once, then reuse the index and
    /// never resolve again after a list mutation.
    fn uid_index(&self, uid: u32) -> Option<usize> {
        if uid == 0 {
            return None;
        }
        self.items.iter().position(|it| it.uid == uid)
    }
    /// Slot currently wearing this uid, if any.
    fn worn_slot(&self, uid: u32) -> Option<usize> {
        if uid == 0 {
            return None;
        }
        self.equip_uid.iter().position(|&u| u == uid)
    }
    fn bonus_hp(&self) -> u32 {
        self.worn().map(|(d, g)| attune::scaled(d.bonus_max_hp, g)).sum()
    }
    /// Worn grades in look order (head, upper, lower, gloves, boots, weapon, shield) for other players' sheen.
    fn look_grades(&self) -> [u8; 7] {
        let mut g = [0u8; 7];
        g.copy_from_slice(&self.equip_grades[..7]);
        g
    }
    fn has_worn_grade(&self) -> bool {
        self.look_grades().iter().any(|&g| g > 0)
    }
    /// The kingdom set worn in the most pieces, if it reaches the first threshold: (family id, pieces).
    fn best_set(&self) -> Option<(u8, usize)> {
        let mut counts = [0u8; 20];
        for (d, _) in self.worn() {
            if let Some(c) = counts.get_mut(d.family as usize) {
                *c += 1;
            }
        }
        counts
            .iter()
            .copied()
            .enumerate()
            .filter(|&(_, c)| c >= 2)
            .max_by_key(|&(_, c)| c)
            .map(|(f, c)| (f as u8, c as usize))
    }
    /// Set percentages on the worn totals: (max HP, damage, defence).
    fn set_pcts(&self) -> (u8, u8, u8) {
        self.best_set().map_or((0, 0, 0), |(_, n)| gear::set_bonus(n))
    }
    fn defense(&self) -> u32 {
        let b: u32 = self.worn().map(|(d, g)| attune::scaled(d.defense, g)).sum();
        b * (100 + self.set_pcts().2 as u32) / 100
    }
    fn refresh_look(&mut self) {
        let mut look = [0u8; 7];
        for (i, l) in look.iter_mut().enumerate() {
            if let Some(d) = (self.equipment[i] != 0)
                .then(|| story::item(self.equipment[i]))
                .flatten()
            {
                // Byte layout for every slot: bits 4-7 = set tier + 1 (1..=10), bits 0-2 = weapon type (weapon slot only),
                // bit 3 = relaxed stance. Ten sets per people no longer fit a family id in three bits; the client derives the
                // family from the tier and the character's people (family = tier * 2 + people).
                let tier = (gear::family_tier(d.family) as u8).min(9) + 1;
                let code = if d.wtype != gear::WT_NONE { d.wtype & 7 } else { 0 };
                *l = (tier << 4) | code;
            }
        }
        if self.relaxed && look[5] != 0 {
            look[5] |= 8; // bit 3 of the weapon byte: relaxed stance (weapon type uses bits 0-2)
        }
        self.look = look;
    }
    fn max_fp(&self) -> u32 {
        content::RESOURCE_MAX + FP_PER_LEVEL * (self.level - 1)
    }
    fn bag_capacity(&self) -> usize {
        self.bags as usize * BAG_SLOTS
    }
    fn max_hp(&self) -> u32 {
        let base = content::BASE_HP + content::HP_PER_LEVEL * (self.level - 1) + self.bonus_hp();
        base * (100 + self.set_pcts().0 as u32) / 100
    }
    fn weapon_damage(&self) -> u32 {
        let b: u32 = self.worn().map(|(d, g)| attune::scaled(d.bonus_damage, g)).sum();
        let base = content::BASE_WEAPON_DAMAGE + content::DAMAGE_PER_LEVEL * (self.level - 1) + b;
        base * (100 + self.set_pcts().1 as u32) / 100
    }
    fn alive(&self) -> bool {
        self.dead_until.is_none()
    }
    /// Weapon type in the weapon slot, `gear::WT_NONE` when empty or not a weapon.
    fn weapon_type(&self) -> u8 {
        (self.equipment[gear::SLOT_WEAPON as usize] != 0)
            .then(|| story::item(self.equipment[gear::SLOT_WEAPON as usize]))
            .flatten()
            .map(|d| d.wtype)
            .unwrap_or(gear::WT_NONE)
    }
    fn xp_into_level(&self) -> (u32, u32) {
        let cur = *story::XP_TO_LEVEL
            .get(self.level as usize - 1)
            .unwrap_or(story::XP_TO_LEVEL.last().unwrap());
        match story::XP_TO_LEVEL.get(self.level as usize) {
            Some(&next) => (self.xp.saturating_sub(cur), next.saturating_sub(cur)),
            None => (1, 1), // max level: full bar
        }
    }
}

pub struct World {
    pub zone: &'static ZoneDef,
    pub(crate) players: Vec<Player>,
    pub(crate) index: HashMap<SocketAddr, usize>,
    by_id: HashMap<u32, usize>,
    mobs: Vec<Mob>,
    mob_grid: Vec<Vec<u32>>,
    player_grid: Vec<Vec<u32>>,
    cand_p: Vec<(f32, u32)>,
    cand_m: Vec<(f32, u32)>,
    /// Reused snapshot buffers: at 1000 players two fresh Vecs per player per tick is real allocation churn.
    /// `snap_*` holds the built view, `delta_*` the differences that actually go on the wire.
    snap_p: Vec<PlayerState>,
    snap_m: Vec<MobState>,
    delta_p: Vec<PlayerDelta>,
    delta_m: Vec<MobDelta>,
    delta_gone: Vec<u32>,
    /// Ids in the current view, so the seen maps can be pruned without a second pass.
    vis_ids: std::collections::HashSet<u32>,
    next_id: u32,
    tick: u64,
    hello_budget: u32,
    ledger: Box<dyn Ledger + Send>,
    outbox: Vec<(SocketAddr, ServerMsg)>,
    rng: u64,
    fx: Vec<Fx>,
    turrets: Vec<Turret>,
    next_fx: u32,
    evicted: Vec<SocketAddr>,
    /// Development only: LEMURIAN_DEV_SPAWN="x,y" and LEMURIAN_DEV_LEVEL=n let screenshots reach any landmark.
    dev_spawn: Option<(f32, f32)>,
    dev_level: u32,
    /// Development only: LEMURIAN_DEV_TIER=2 dresses screenshots in the specialist job.
    dev_tier: u8,
    /// Development only: LEMURIAN_GM=1 turns the two test multipliers on, for headless quest verification.
    /// LEMURIAN_GM_SPEED (default 3, clamped 1-20) scales player movement for every body, so a bot crosses
    /// the map in seconds instead of minutes; LEMURIAN_GM_XP (default 10, clamped 1-1000) scales every XP
    /// award so the line's level gates stop being a grind. Both are 1 (off) unless LEMURIAN_GM is set.
    gm_speed: f32,
    gm_xp: u32,
    /// Development only: LEMURIAN_DEV_GEAR=<family id 0..19> dresses new characters in a full set, ignoring level and class.
    dev_gear: Option<u8>,
    /// Tick before which a node cannot be mined again (keyed by node id).
    node_ready: HashMap<u16, u64>,
    /// Grain drawn today per account token: (day number, count). Saved (save v9), so a relog does not reset it.
    grain_day: HashMap<u64, (u32, u16)>,
    /// Saves of players who just left (idle eviction); drained by `take_saves`.
    final_saves: Vec<(u64, store::SaveData)>,
    /// Journal totals of the money: everything created and everything destroyed since the server started.
    pub kepeng_minted: u64,
    /// Grains drawn by mining plus grains burned by attunement. The Dreaming Vein's future boss phases read it.
    pub vein_stir: u64,
    pub kepeng_burned: u64,
    /// Characters that walked into a portal this tick: (address, target zone id, x, y). The router moves them.
    transfers: Vec<(SocketAddr, u8, f32, f32)>,
    /// Arrivals and departures waiting to be told to the zone, flushed once per tick as one message per chunk.
    /// Sending each event on its own made a join storm queue tens of thousands of packets for one tick.
    name_events: Vec<(u32, Option<String>)>,
    /// Open player trades and pending invitations (docs/design/trade.md). Players are named by entity id, since a
    /// slot in `players` is reused by `swap_remove` when someone leaves.
    trades: Vec<Trade>,
    invites: Vec<Invite>,
    /// Addresses waiting on a language-model answer, so one player cannot queue several provider calls.
    llm_pending: std::collections::HashSet<SocketAddr>,
    /// Commit counter that names each finished trade in the ledger journal.
    next_trade: u64,
    /// Open parties, indexed by `Player::party - 1` (docs/design/party.md). Session state only.
    parties: Vec<Party>,
    /// Party invitations waiting for an answer.
    party_invites: Vec<Invite>,
    /// Time spent building snapshots since the last report (benchmark instrumentation).
    pub snap_build: std::time::Duration,
}

/// One open player trade. Offered pieces stay in their owner's bag until both sides lock; the swap then moves
/// every entry in one step, giving the receiver fresh uids.
struct Trade {
    a: u32,
    b: u32,
    a_items: Vec<u32>,
    b_items: Vec<u32>,
    a_kepeng: u64,
    b_kepeng: u64,
    a_ok: bool,
    b_ok: bool,
    opened: u64,
}

/// A trade request waiting for the target to accept.
struct Invite {
    from: u32,
    to: u32,
    at: u64,
}

/// One open party. Members are entity ids in join order: `members[0]` is the leader, so promotion is a shift.
/// The party holds no items or money, so there is nothing to save or journal.
struct Party {
    leader: u32,
    members: Vec<u32>,
}

/// Appearance bytes (skin 1-7, hair 1-12, eyes 1-12, height 1-5, build 1-4; 0 = the model's own) are indices into client tables; anything out of range is clamped so a modified client cannot send garbage to others.
fn clean_app(a: [u8; 7]) -> [u8; 7] {
    [a[0].min(1), a[1].min(7), a[2].min(12), a[3].min(12), a[4].min(5), a[5].min(4), a[6].min(6)]
}

fn cell_of(x: f32, y: f32) -> (usize, usize) {
    let f = |v: f32| (((v + MAP_HALF) / CELL).floor().max(0.0) as usize).min(GRID_N - 1);
    (f(x), f(y))
}

/// Days since the Unix epoch, used for the mining daily cap.
fn day_number() -> u32 {
    std::time::SystemTime::now()
        .duration_since(std::time::UNIX_EPOCH)
        .map(|d| (d.as_secs() / 86_400) as u32)
        .unwrap_or(0)
}

fn dist(ax: f32, ay: f32, bx: f32, by: f32) -> f32 {
    ((ax - bx).powi(2) + (ay - by).powi(2)).sqrt()
}

/// Development only: `LEMURIAN_GM=1` (or any value but `0`) turns the headless-test multipliers on.
/// Never set it on a live server: it moves every player faster and multiplies every XP award.
fn gm_test() -> bool {
    std::env::var("LEMURIAN_GM").is_ok_and(|v| !v.is_empty() && v != "0")
}

/// A snapshot rides in one datagram. Both lists are nearest-first, so drop the farthest mobs and then the farthest
/// players (never the player themselves) until the encoded size is back inside `MAX_PACKET`.
fn fit_snapshot(players: &mut Vec<PlayerState>, mobs: &mut Vec<MobState>) {
    let budget = MAX_PACKET - SNAPSHOT_OVERHEAD;
    let bytes = |p: usize, m: usize| p * PlayerState::WIRE_BYTES + m * MobState::WIRE_BYTES;
    while bytes(players.len(), mobs.len()) > budget {
        if !mobs.is_empty() {
            mobs.pop();
        } else if players.len() > 1 {
            players.pop();
        } else {
            break;
        }
    }
}

fn new_mob(index: usize, kind: u16, x: f32, y: f32, dormant: u8) -> Mob {
    let def = zone::mob_def(kind).expect("spawn uses a known mob kind");
    Mob {
        id: MOB_BASE + 1 + index as u32,
        kind,
        def,
        x,
        y,
        home: (x, y),
        hp: if dormant != 0 { 0 } else { def.hp },
        max_hp: def.hp,
        respawn_at: None,
        target: None,
        next_attack: 0,
        state: 0,
        ledger: Vec::new(),
        race_damage: [0; RACE_SLOTS],
        participants: 0,
        recount_at: 0,
        phase: 0,
        enrage_at: 0,
        add: dormant == 1,
        wave: dormant == 2,
        burn: None,
        tether_until: 0,
        taunt: None,
        pulse_at: 0,
        pulse_warned: false,
    }
}

/// Wire state byte: bits 0-1 AI state, bits 2-3 boss phase, bit 4 enraged. Packing keeps a snapshot entry at 23 B.
fn packed_state(m: &Mob) -> u8 {
    (m.state & 3) | ((m.phase & 3) << 2) | if m.enrage_at != 0 { 1 << 4 } else { 0 }
}

/// The audit hub: in memory, plus a JSON-lines writer thread when `LEMURIAN_JOURNAL_PATH` is set, so the tick
/// never waits on a disk. Without the variable the journal stays in memory (tests and dev runs).
fn journal_ledger() -> Box<dyn Ledger + Send> {
    if let Ok(path) = std::env::var("LEMURIAN_JOURNAL_PATH") {
        match ledger::JsonlSink::open(&path) {
            Ok(sink) => {
                tracing::info!("ledger journal -> {path}");
                return Box::new(MemLedger::with_sink(sink, 4096));
            }
            Err(e) => tracing::warn!("cannot open journal {path}: {e}; keeping it in memory"),
        }
    }
    Box::new(MemLedger::new())
}

impl Default for World {
    fn default() -> Self {
        World::new(&zone::KEMUNING)
    }
}

impl World {
    pub fn new(zone: &'static ZoneDef) -> Self {
        let mut mobs: Vec<Mob> = zone::spawn_points(zone)
            .into_iter()
            .enumerate()
            .map(|(i, (k, x, y))| new_mob(i, k, x, y, 0))
            .collect();
        // Dormant slots for the boss's phase-2 adds and for the forge wave.
        let (bx, by) = mobs
            .iter()
            .find(|m| m.def.boss)
            .map(|m| (m.x, m.y))
            .unwrap_or((0.0, 0.0));
        for _ in 0..zone.boss_add_slots {
            let i = mobs.len();
            mobs.push(new_mob(i, zone.boss_add_kind, bx, by, 1));
        }
        for _ in 0..zone.wave_slots {
            let i = mobs.len();
            mobs.push(new_mob(
                i,
                zone.wave_kind,
                zone.wave_at.0,
                zone.wave_at.1,
                2,
            ));
        }
        World {
            zone,
            players: Vec::new(),
            index: HashMap::new(),
            by_id: HashMap::new(),
            mobs,
            mob_grid: vec![Vec::new(); GRID_N * GRID_N],
            player_grid: vec![Vec::new(); GRID_N * GRID_N],
            cand_p: Vec::new(),
            cand_m: Vec::new(),
            snap_p: Vec::new(),
            snap_m: Vec::new(),
            delta_p: Vec::new(),
            delta_m: Vec::new(),
            delta_gone: Vec::new(),
            vis_ids: std::collections::HashSet::new(),
            next_id: 0,
            tick: 0,
            hello_budget: HELLOS_PER_TICK,
            ledger: journal_ledger(),
            outbox: Vec::new(),
            rng: 0x9E37_79B9_7F4A_7C15 ^ ((zone.id as u64 + 1) * 0x2545_F491_4F6C_DD1D),
            fx: Vec::new(),
            turrets: Vec::new(),
            next_fx: 0,
            evicted: Vec::new(),
            dev_spawn: std::env::var("LEMURIAN_DEV_SPAWN").ok().and_then(|v| {
                let (x, y) = v.split_once(',')?;
                Some((
                    x.trim().parse::<f32>().ok()?.clamp(-95.0, 95.0),
                    y.trim().parse::<f32>().ok()?.clamp(-95.0, 95.0),
                ))
            }),
            dev_gear: std::env::var("LEMURIAN_DEV_GEAR")
                .ok()
                .and_then(|v| v.parse::<u8>().ok())
                .filter(|&f| (f as usize) < gear::FAMILIES.len()),
            node_ready: HashMap::new(),
            grain_day: HashMap::new(),
            final_saves: Vec::new(),
            kepeng_minted: 0,
            vein_stir: 0,
            kepeng_burned: 0,
            transfers: Vec::new(),
            name_events: Vec::new(),
            trades: Vec::new(),
            invites: Vec::new(),
            llm_pending: std::collections::HashSet::new(),
            next_trade: 0,
            parties: Vec::new(),
            party_invites: Vec::new(),
            snap_build: std::time::Duration::ZERO,
            dev_level: std::env::var("LEMURIAN_DEV_LEVEL")
                .ok()
                .and_then(|v| v.parse::<u32>().ok())
                .unwrap_or(1)
                .clamp(1, story::MAX_LEVEL),
            dev_tier: std::env::var("LEMURIAN_DEV_TIER")
                .ok()
                .and_then(|v| v.parse::<u8>().ok())
                .unwrap_or(1)
                .clamp(1, 3),
            gm_speed: if gm_test() {
                std::env::var("LEMURIAN_GM_SPEED")
                    .ok()
                    .and_then(|v| v.parse::<f32>().ok())
                    .unwrap_or(3.0)
                    .clamp(1.0, 20.0)
            } else {
                1.0
            },
            gm_xp: if gm_test() {
                std::env::var("LEMURIAN_GM_XP")
                    .ok()
                    .and_then(|v| v.parse::<u32>().ok())
                    .unwrap_or(10)
                    .clamp(1, 1000)
            } else {
                1
            },
        }
    }

    fn roll(&mut self) -> u32 {
        self.rng ^= self.rng << 13;
        self.rng ^= self.rng >> 7;
        self.rng ^= self.rng << 17;
        (self.rng % 100) as u32
    }

    /// A value in `0..n` from the same xorshift. Two rounds, so a 300-way weighted pick does not cluster on the
    /// low bits the way a single `% 100`-shaped fold does.
    fn roll64(&mut self, n: u64) -> u64 {
        if n == 0 {
            return 0;
        }
        self.rng ^= self.rng << 13;
        self.rng ^= self.rng >> 7;
        self.rng ^= self.rng << 17;
        self.rng ^= self.rng << 13;
        self.rng ^= self.rng >> 7;
        self.rng ^= self.rng << 17;
        self.rng % n
    }

    fn mob_slot(&self, id: u32) -> Option<usize> {
        let i = id.checked_sub(MOB_BASE + 1)? as usize;
        (i < self.mobs.len()).then_some(i)
    }

    fn push(&mut self, pi: usize, msg: ServerMsg) {
        let a = self.players[pi].addr;
        self.outbox.push((a, msg));
    }

    fn notice(&mut self, pi: usize, kind: u8, text: impl Into<String>) {
        self.push(
            pi,
            ServerMsg::Notice {
                kind,
                text: text.into(),
            },
        );
    }

    /// Known sender + token bucket. Returns the player's slot.
    fn admit(&mut self, from: SocketAddr) -> Option<usize> {
        let i = *self.index.get(&from)?;
        let p = &mut self.players[i];
        if p.tokens < 1.0 {
            return None; // flooding: drop
        }
        p.tokens -= 1.0;
        p.last_seen = self.tick;
        Some(i)
    }

    fn check_seq(&mut self, i: usize, seq: u32) -> bool {
        let p = &mut self.players[i];
        if seq <= p.last_seq {
            return false;
        }
        p.last_seq = seq;
        true
    }

    // ------------------------------------------------------------------ client messages

    /// Creates (or re-welcomes) a player. `save` restores a persisted character; the class then comes from the save.
    /// A new persisted character starts in the first (Lv 1-5) set of its people with the job's weapon.
    fn give_starter_kit(&mut self, pi: usize) {
        let (race, class) = (self.players[pi].race, self.players[pi].class);
        let Some(fam) = gear::FAMILIES.iter().find(|f| f.race == race && f.tier == 0) else { return };
        let wt = gear::starter_weapon_type(class);
        let mut kit: Vec<(usize, u32)> = [0usize, 1, 2, 3, 4].iter().map(|&k| (k, gear::item_id(fam.id, k))).collect();
        kit.push((gear::SLOT_WEAPON as usize, gear::weapon_id(fam.id, wt)));
        if !gear::two_handed(wt) {
            kit.push((gear::SLOT_SHIELD as usize, gear::item_id(fam.id, 5)));
        }
        let p = &mut self.players[pi];
        for (slot, id) in kit {
            let uid = p.push_item(id, 1, 0);
            p.equipment[slot] = id;
            p.equip_uid[slot] = uid;
        }
        p.push_item(story::POTION_HP_S, 10, 0);
        p.push_item(story::POTION_FP_S, 10, 0);
        p.kepeng += 30;
        self.kepeng_minted += 30;
        let id = p.id;
        self.ledger.credit(id, Currency::Kepeng, 30, "starter purse");
        p.refresh_look();
    }

    /// Snapshot of what persists.
    fn to_save(&self, pi: usize) -> store::SaveData {
        let p = &self.players[pi];
        store::SaveData {
            version: store::SAVE_VERSION,
            class: p.class,
            level: p.level,
            xp: p.xp,
            x: p.x,
            y: p.y,
            items: p.items.iter().map(|s| (s.id, s.count, s.grade, s.uid)).collect(),
            equipment: p
                .equipment
                .iter()
                .zip(p.equip_uid.iter())
                .zip(p.equip_grades.iter())
                .map(|((&id, &uid), &grade)| (id, uid, grade))
                .collect(),
            next_uid: p.next_uid,
            mastery: p.mastery.to_vec(),
            done: p.done.clone(),
            flags: p.flags.iter().map(|f| f.to_string()).collect(),
            relaxed: p.relaxed,
            app: p.app,
            bags: p.bags,
            kepeng: p.kepeng,
            skill_uses: p.skill_uses.to_vec(),
            job_tier: p.job_tier,
            job_branch: p.job_branch,
            road_kills: p.road_kills,
            zone: self.zone.id,
            grain_day: self.grain_day.get(&p.token).copied().unwrap_or((0, 0)),
            spirit: p.spirit.map(|s| store::SpiritSave {
                vessel: s.vessel,
                bond: s.bond,
                strain: s.strain,
                bound: s.bound,
                counter: s.counter,
            }),
            spirit_day: p.spirit_day,
            spirit_week: p.spirit_week,
            name: p.name.clone(),
        }
    }

    /// Restores a saved character into a freshly created player; everything is validated against current content.
    fn apply_save(&mut self, pi: usize, d: &store::SaveData) {
        let half = MAP_HALF - 5.0;
        let p = &mut self.players[pi];
        p.level = d.level.clamp(1, story::MAX_LEVEL);
        if !d.name.is_empty() {
            p.name = clean_name(&d.name);
        }
        p.bags = d.bags.clamp(1, MAX_BAGS);
        p.kepeng = d.kepeng;
        p.job_tier = d.job_tier.clamp(1, 3);
        p.job_branch = if p.job_tier >= 2 && content::job::branches(p.class).contains(&d.job_branch) { d.job_branch } else { gear::WT_NONE };
        if p.job_branch == gear::WT_NONE {
            p.job_tier = 1;
        }
        p.road_kills = d.road_kills;
        for (i, &u) in d.skill_uses.iter().enumerate().take(16) {
            p.skill_uses[i] = u.min(1_000_000);
        }
        self.kepeng_minted += d.kepeng; // money loaded from a save counts as already in the world
        p.xp = d.xp.max(story::XP_TO_LEVEL[p.level as usize - 1]);
        p.x = if d.x.is_finite() {
            d.x.clamp(-half, half)
        } else {
            p.x
        };
        p.y = if d.y.is_finite() {
            d.y.clamp(-half, half)
        } else {
            p.y
        };
        p.items.clear();
        p.next_uid = 0;
        let cap = p.bags as usize * BAG_SLOTS;
        for &(id, n, grade, uid) in d.items.iter().take(cap) {
            if n == 0 || story::item(id).is_none() {
                continue;
            }
            if uid != 0 && p.uid_index(uid).is_none() {
                p.push_item_as(id, n, grade.min(attune::MAX), uid);
            } else {
                p.push_item(id, n, grade.min(attune::MAX));
            }
        }
        p.next_uid = p.next_uid.max(d.next_uid);
        for (slot, &(id, uid, grade)) in d.equipment.iter().enumerate().take(EQUIP_SLOTS) {
            // A version-9 character may have worn a mustika as an amulet. It is a vessel now, not a worn piece:
            // leave its bag copy alone and clear the slot (never delete the item).
            let wearable = story::item(id).is_some_and(|def| {
                id != 0 && def.slot != gear::SLOT_NONE && !def.quest_item
            });
            if !wearable {
                continue;
            }
            // The named uid must still exist and still be that definition; a stale uid falls back to the first bag
            // copy of the definition that no other slot wears (v10 saves are synthesized that way by the store).
            let at = p
                .uid_index(uid)
                .filter(|&i| p.items[i].id == id)
                .or_else(|| p.items.iter().position(|s| s.id == id && !p.equip_uid.contains(&s.uid)));
            if let Some(i) = at {
                p.equipment[slot] = id;
                p.equip_uid[slot] = p.items[i].uid;
                p.equip_grades[slot] = grade.min(attune::MAX);
            }
        }
        let vessel_in_bag = d.spirit.is_some_and(|s| p.items.iter().any(|st| st.id == s.vessel));
        p.spirit = d.spirit.and_then(|s| {
            // Only the people's own vessel is valid, and a bound spirit needs its stone in the bag.
            (spirit::vessel_for(p.race) == Some(s.vessel) && vessel_in_bag).then_some(SpiritSlot {
                vessel: s.vessel,
                bond: s.bond.min(spirit::BOND_MAX),
                strain: s.strain.min(spirit::STRAIN_MAX),
                bound: s.bound,
                counter: s.counter.min(spirit::every(1)),
                ready: 0,
                rest_at: 0,
            })
        });
        p.spirit_day = d.spirit_day;
        p.spirit_week = d.spirit_week;
        for (t, &m) in d.mastery.iter().enumerate().take(gear::WT_COUNT) {
            p.mastery[t] = m;
        }
        p.done = d.done.clone();
        p.flags = d
            .flags
            .iter()
            .filter_map(|f| story::intern_flag(f))
            .collect();
        p.relaxed = d.relaxed;
        p.app = d.app;
        p.hp = p.max_hp();
        p.refresh_look();
        // The mining tally is per account and survives a restart, so a relog cannot mine past the daily cap.
        if d.grain_day.1 > 0 {
            let token = p.token;
            self.grain_day.insert(token, d.grain_day);
        }
    }

    /// Every persisted player right now (used when the server shuts down).
    pub fn save_all(&mut self) -> Vec<(u64, store::SaveData)> {
        let mut out = std::mem::take(&mut self.final_saves);
        for pi in 0..self.players.len() {
            if self.players[pi].token != 0 {
                out.push((self.players[pi].token, self.to_save(pi)));
            }
        }
        out
    }

    /// Saves due now (about once a minute per player, staggered by id) plus the final saves of players who left.
    pub fn take_saves(&mut self) -> Vec<(u64, store::SaveData)> {
        let mut out = std::mem::take(&mut self.final_saves);
        for pi in 0..self.players.len() {
            let p = &self.players[pi];
            if p.token != 0 && (self.tick + p.id as u64 * 7) % SAVE_INTERVAL_TICKS == 0 {
                out.push((p.token, self.to_save(pi)));
            }
        }
        out
    }

    pub fn join(
        &mut self,
        from: SocketAddr,
        class: u16,
        name: &str,
        token: u64,
        save: Option<&store::SaveData>,
        app: [u8; 7],
    ) -> Option<ServerMsg> {
        let class = save.map(|d| d.class).unwrap_or(class);
        if let Some(&i) = self.index.get(&from) {
            // A repeated hello from the same socket: answer it and resend the view from scratch (the client may have
            // dropped what it knew while the link was quiet).
            self.players[i].keyframe_at = 0;
            return Some(ServerMsg::Welcome {
                id: self.players[i].id,
            });
        }
        // The same character coming back from a new socket (a NAT rebind or a client restart) takes over its live
        // body instead of joining twice: the old address stops being this character's address.
        if token != 0 {
            if let Some(i) = self.players.iter().position(|p| p.token == token) {
                let old = self.players[i].addr;
                self.index.remove(&old);
                self.index.insert(from, i);
                self.players[i].addr = from;
                self.players[i].last_seen = self.tick;
                self.evicted.push(old); // let the router forget the stale socket
                self.players[i].keyframe_at = 0; // a new socket may know nothing about the zone yet
                tracing::info!("player {} reconnected from {from}", self.players[i].id);
                return Some(ServerMsg::Welcome {
                    id: self.players[i].id,
                });
            }
        }
        if self.hello_budget == 0 || self.players.len() >= MAX_PLAYERS {
            return None;
        }
        let cdef = content::class(class)?; // unknown class: no character
        if cdef.race != self.zone.race {
            return None; // wrong zone: the router should have sent this player elsewhere
        }
        self.hello_budget -= 1;
        self.next_id += 1;
        let id = self.next_id;
        let slot = self.players.len();
        self.index.insert(from, slot);
        self.by_id.insert(id, slot);
        let (sx, sy) = self.dev_spawn.unwrap_or(self.zone.spawn);
        let lvl = self.dev_level;
        self.players.push(Player {
            id,
            name: clean_name(name),
            addr: from,
            x: sx,
            y: sy,
            dir: (0.0, 0.0),
            last_seq: 0,
            class,
            race: cdef.race,
            level: lvl,
            xp: story::XP_TO_LEVEL[lvl as usize - 1],
            hp: content::BASE_HP + content::HP_PER_LEVEL * (lvl - 1),
            resource: content::RESOURCE_MAX + FP_PER_LEVEL * (lvl - 1),
            cooldowns: [0; 16],
            active: Vec::new(),
            done: Vec::new(),
            flags: Vec::new(),
            items: Vec::new(),
            next_uid: 0,
            equipment: [0; EQUIP_SLOTS],
            equip_uid: [0; EQUIP_SLOTS],
            equip_grades: [0; EQUIP_SLOTS],
            look: [0; 7],
            mastery: [0; gear::WT_COUNT],
            relaxed: false,
            app: [0; 7],
            token,
            tokens: BUCKET_MAX,
            last_seen: self.tick,
            chat_next: 0,
            dead_until: None,
            last_hurt: 0,
            arena_warn_at: 0,
            pit_luck: 0,
            channel: None,
            overclock_until: 0,
            penalty_casts: 0,
            talking: None,
            sent: (0, 0, 0, 0, 0, 0),
            bags: 1,
            skill_uses: [0; 16],
            jamu_ready: 0,
            job_tier: self.dev_tier,
            job_branch: gear::WT_NONE,
            road_kills: 0,
            portal_ticks: 0,
            portal_lock_until: 0,
            kepeng: 0,
            spirit: None,
            spirit_day: (0, 0),
            spirit_week: 0,
            energy: ENERGY_MAX,
            running: false,
            exhausted: false,
            potion_cd: [0; 3],
            speed_until: 0,
            shield: (0, 0),
            link: None,
            repair: None,
            view_max_hp: 0,
            seen_p: Vec::new(),
            seen_m: Vec::new(),
            keyframe_at: 0,
            attune_ready: 0,
            party: 0,
        });
        self.players[slot].app = clean_app(app);
        if let Some(d) = save {
            self.apply_save(slot, d);
        } else if token != 0 && self.dev_gear.is_none() {
            self.give_starter_kit(slot);
        }
        if let (Some(fam), None) = (self.dev_gear, save) {
            let kinds = [
                gear::SLOT_HEAD,
                gear::SLOT_UPPER,
                gear::SLOT_LOWER,
                gear::SLOT_GLOVES,
                gear::SLOT_BOOTS,
                gear::SLOT_WEAPON,
                gear::SLOT_SHIELD,
            ];
            // LEMURIAN_DEV_WTYPE=0..6 picks the weapon type (default knife); shields only go with the knife.
            let wt = std::env::var("LEMURIAN_DEV_WTYPE")
                .ok()
                .and_then(|v| v.parse::<u8>().ok())
                .filter(|&t| (t as usize) < gear::WT_COUNT)
                .unwrap_or(gear::WT_KNIFE);
            for (k, &slot_idx) in [0usize, 1, 2, 3, 4, 8, 5].iter().zip(kinds.iter()) {
                if *k == 5 && gear::two_handed(wt) {
                    continue;
                }
                let item = if *k == 8 {
                    gear::weapon_id(fam, wt)
                } else {
                    gear::item_id(fam, *k)
                };
                let p = &mut self.players[slot];
                let uid = p.push_item(item, 1, 0);
                p.equipment[slot_idx as usize] = item;
                p.equip_uid[slot_idx as usize] = uid;
            }
            self.players[slot].refresh_look();
            // One spare of the next tier, worn by nobody, so screenshots can show the bag tooltip's comparison.
            if let Some(base) = gear::FAMILIES.iter().find(|f| f.id == fam) {
                if let Some(next) = gear::FAMILIES.iter().find(|f| f.race == base.race && f.tier == base.tier + 1) {
                    self.players[slot].push_item(gear::item_id(next.id, gear::SLOT_UPPER as usize), 1, 0);
                }
            }
        }
        // Development only: LEMURIAN_DEV_GRAIN=n puts Mustika Grain in a screenshot character's bag, and
        // LEMURIAN_DEV_GRADE=n gives every worn piece that grade (0..=7), so the strip and grade sheen can be shot.
        if let Some(n) = std::env::var("LEMURIAN_DEV_GRAIN").ok().and_then(|v| v.parse::<u32>().ok()).filter(|&n| n > 0)
        {
            self.players[slot].push_item(story::MUSTIKA_GRAIN, n.min(99), 0);
        }
        // Development only: LEMURIAN_DEV_SPIRIT=<bond 0..100> puts this people's mustika in the bag and binds it at
        // that bond (0 = carried but dormant), so the medallion, panel and ward/brand can be shot and probed.
        if let Some(bond) = std::env::var("LEMURIAN_DEV_SPIRIT")
            .ok()
            .and_then(|v| v.parse::<u8>().ok())
            .filter(|&b| b <= spirit::BOND_MAX)
        {
            let p = &mut self.players[slot];
            if let Some(vessel) = spirit::vessel_for(p.race) {
                if !p.items.iter().any(|s| s.id == vessel) {
                    p.push_item(vessel, 1, 0);
                }
                p.spirit = Some(SpiritSlot {
                    vessel,
                    bond: bond.max(1),
                    strain: 0,
                    bound: bond > 0,
                    counter: 0,
                    ready: 0,
                    rest_at: 0,
                });
            }
        }
        // Development only: LEMURIAN_DEV_KEPENG=n seeds the wallet so an attunement can be shot end to end.
        if let Some(k) = std::env::var("LEMURIAN_DEV_KEPENG").ok().and_then(|v| v.parse::<u64>().ok()) {
            self.mint_kepeng(slot, k, "dev");
        }
        if let Some(grade) = std::env::var("LEMURIAN_DEV_GRADE")
            .ok()
            .and_then(|v| v.parse::<u8>().ok())
            .filter(|&g| g <= attune::MAX)
        {
            let p = &mut self.players[slot];
            for i in 0..gear::EQUIP_SLOTS {
                if p.equipment[i] != 0 {
                    p.equip_grades[i] = grade;
                }
            }
        }
        self.send_world_info(slot);
        self.send_name_list(slot);
        let joined_name = self.players[slot].name.clone();
        self.broadcast_name(id, Some(&joined_name));
        tracing::info!("player {id} joined from {from}");
        Some(ServerMsg::Welcome { id })
    }

    pub fn handle(&mut self, from: SocketAddr, msg: ClientMsg) -> Option<ServerMsg> {
        match msg {
            ClientMsg::Hello { name, class, token, app } => self.join(from, class, &name, token, None, app),
            ClientMsg::Input { seq, dir_x, dir_y } => {
                let i = self.admit(from)?;
                if !dir_x.is_finite() || !dir_y.is_finite() || !self.check_seq(i, seq) {
                    return None; // replay / stale / NaN injection
                }
                // Clamp intent to unit length: speed hacks via huge vectors do nothing.
                let len = (dir_x * dir_x + dir_y * dir_y).sqrt();
                let p = &mut self.players[i];
                p.dir = if len > 1.0 {
                    (dir_x / len, dir_y / len)
                } else {
                    (dir_x, dir_y)
                };
                None
            }
            ClientMsg::Cast { seq, skill, target } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) || !self.players[i].alive() {
                    return None;
                }
                self.cast(i, skill, target);
                None
            }
            ClientMsg::Attack { seq, target } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) || !self.players[i].alive() {
                    return None;
                }
                let tick = self.tick;
                if tick < self.players[i].cooldowns[0] {
                    return None; // cooldown is server-owned; spamming does nothing
                }
                let mi = self.mob_slot(target)?;
                let (range, cd, pct) = gear::basic_attack(self.players[i].weapon_type());
                if !self.in_range(i, mi, range) {
                    return None;
                }
                self.players[i].cooldowns[0] = tick + cd;
                let dmg = self.players[i].weapon_damage() * pct / 100;
                self.hit_mob_direct(i, mi, dmg);
                None
            }
            ClientMsg::Interact { seq, target } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) || !self.players[i].alive() {
                    return None;
                }
                if target > NPC_BASE && target < NODE_BASE {
                    self.talk(i, (target - NPC_BASE) as u16);
                } else if target > NODE_BASE {
                    self.use_node(i, (target - NODE_BASE) as u16);
                }
                None
            }
            ClientMsg::Attune { seq, npc, uid } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) || !self.players[i].alive() {
                    return None;
                }
                self.attune_uid(i, npc, uid);
                None
            }
            ClientMsg::Spirit { seq, site, action } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) || !self.players[i].alive() {
                    return None;
                }
                self.spirit_action(i, site, action);
                None
            }
            ClientMsg::MoveItem { seq, from: a, to: b } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) || !self.players[i].alive() {
                    return None;
                }
                self.move_item(i, a as usize, b as usize);
                None
            }
            ClientMsg::TradeInvite { seq, target } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) || !self.players[i].alive() {
                    return None;
                }
                let id = self.players[i].id;
                self.trade_invite(id, target);
                None
            }
            ClientMsg::TradeAccept { seq, from: who } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) || !self.players[i].alive() {
                    return None;
                }
                let id = self.players[i].id;
                self.trade_accept(id, who);
                None
            }
            ClientMsg::TradeOffer { seq, uid } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) || !self.players[i].alive() {
                    return None;
                }
                let id = self.players[i].id;
                self.trade_offer(id, uid);
                None
            }
            ClientMsg::TradeWithdraw { seq, uid } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) || !self.players[i].alive() {
                    return None;
                }
                let id = self.players[i].id;
                self.trade_withdraw(id, uid);
                None
            }
            ClientMsg::TradeKepeng { seq, amount } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) || !self.players[i].alive() {
                    return None;
                }
                let id = self.players[i].id;
                self.trade_kepeng(id, amount);
                None
            }
            ClientMsg::TradeLock { seq, on } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) || !self.players[i].alive() {
                    return None;
                }
                let id = self.players[i].id;
                self.trade_lock(id, on);
                None
            }
            ClientMsg::TradeCancel { seq } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) {
                    return None;
                }
                let id = self.players[i].id;
                self.trade_cancel(id);
                None
            }
            ClientMsg::PartyInvite { seq, target } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) || !self.players[i].alive() {
                    return None;
                }
                let id = self.players[i].id;
                self.party_invite(id, target);
                None
            }
            ClientMsg::PartyAccept { seq, from: who } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) || !self.players[i].alive() {
                    return None;
                }
                let id = self.players[i].id;
                self.party_accept(id, who);
                None
            }
            ClientMsg::PartyLeave { seq } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) {
                    return None;
                }
                let id = self.players[i].id;
                self.party_leave(id);
                None
            }
            ClientMsg::Accept { seq, quest } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) || !self.players[i].alive() {
                    return None;
                }
                self.accept(i, quest);
                None
            }
            ClientMsg::TurnIn { seq, quest } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) || !self.players[i].alive() {
                    return None;
                }
                self.turn_in(i, quest, None);
                None
            }
            ClientMsg::Choose { seq, quest, choice } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) || !self.players[i].alive() {
                    return None;
                }
                self.turn_in(i, quest, Some(choice));
                None
            }
            ClientMsg::Equip { seq, uid } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) || !self.players[i].alive() {
                    return None;
                }
                self.equip_uid(i, uid, false);
                None
            }
            ClientMsg::Run { seq, on } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) {
                    return None;
                }
                self.players[i].running = on;
                None
            }
            ClientMsg::Buy { seq, npc, item, count } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) || !self.players[i].alive() {
                    return None;
                }
                self.buy(i, npc, item, count as u32);
                None
            }
            ClientMsg::Sell { seq, npc, uid, count } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) || !self.players[i].alive() {
                    return None;
                }
                self.sell_uid(i, npc, uid, count as u32);
                None
            }
            ClientMsg::JobAdvance { seq, npc } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) || !self.players[i].alive() {
                    return None;
                }
                self.advance_job(i, npc);
                None
            }
            ClientMsg::UseItem { seq, uid } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) || !self.players[i].alive() {
                    return None;
                }
                self.use_item_uid(i, uid);
                None
            }
            ClientMsg::Stance { seq, relaxed } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) {
                    return None;
                }
                self.players[i].relaxed = relaxed;
                self.players[i].refresh_look();
                None
            }
            ClientMsg::Unequip { seq, slot } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) || !self.players[i].alive() {
                    return None;
                }
                self.unequip(i, slot);
                None
            }
            ClientMsg::Ask { seq, npc, text } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) || !self.players[i].alive() || self.tick < self.players[i].chat_next {
                    return None;
                }
                self.players[i].chat_next = self.tick + CHAT_COOLDOWN_TICKS;
                self.ask(i, npc, &text);
                None
            }
            ClientMsg::Chat { seq, text } => {
                let i = self.admit(from)?;
                if !self.check_seq(i, seq) || self.tick < self.players[i].chat_next {
                    return None; // stale, replayed, or speaking again inside the second
                }
                let text = clean_chat(&text);
                if text.is_empty() {
                    return None;
                }
                self.players[i].chat_next = self.tick + CHAT_COOLDOWN_TICKS;
                let msg = ServerMsg::Chat {
                    from: self.players[i].id,
                    name: self.players[i].name.clone(),
                    text,
                };
                for j in 0..self.players.len() {
                    let a = self.players[j].addr;
                    self.outbox.push((a, msg.clone()));
                }
                None
            }
        }
    }

    fn in_range(&self, pi: usize, mi: usize, range: f32) -> bool {
        let (p, m) = (&self.players[pi], &self.mobs[mi]);
        m.hp > 0 && dist(p.x, p.y, m.x, m.y) <= range
    }

    // ------------------------------------------------------------------ skills and combat

    fn cast(&mut self, pi: usize, skill: u16, target: u32) {
        let tick = self.tick;
        if skill == content::SKILL_JAMU {
            let p = &mut self.players[pi];
            if tick < p.jamu_ready {
                return;
            }
            let heal = p.max_hp() * content::JAMU_HEAL_PCT / 100;
            p.hp = (p.hp + heal).min(p.max_hp());
            p.jamu_ready = tick + (content::JAMU_COOLDOWN_MS as u64 * TICK_HZ).div_ceil(1000);
            self.notice(
                pi,
                0,
                "You drink the Jamu. Turmeric and warm ginger: the ache fades.",
            );
            return;
        }
        let Some(def) = content::skill(skill) else {
            return;
        };
        let slot = content::slot(skill);
        let (pclass, plevel, overclock, tier, uses) = {
            let p = &self.players[pi];
            (p.class, p.level, tick < p.overclock_until, p.job_tier, p.skill_uses)
        };
        if def.level > plevel
            || !def.class_ok(pclass)
            || tier < def.tier
            || !def.req_ok(&uses)
            || def.kind == Kind::Todo
            || tick < self.players[pi].cooldowns[slot]
        {
            return;
        }
        let rank = content::rank_for(self.players[pi].skill_uses[slot]);
        let base_cost = content::rank_cost(rank, def.cost);
        let cost = if self.players[pi].penalty_casts > 0 {
            base_cost * 3 / 2
        } else {
            base_cost
        };
        if self.players[pi].resource < cost {
            return;
        }
        let cd = if overclock {
            (def.cooldown_ticks() * 4).div_ceil(5)
        } else {
            def.cooldown_ticks()
        };
        let wd = self.players[pi].weapon_damage();
        let eff_pct = content::rank_effect(rank, def.wd_pct);
        let dmg = wd * eff_pct / 100;
        let landed = match def.kind {
            Kind::SingleDamage => match self.mob_slot(target) {
                Some(mi) if self.in_range(pi, mi, def.range) => {
                    self.hit_mob_direct(pi, mi, dmg);
                    if def.duration_ms > 0 && self.mobs[mi].hp > 0 {
                        let owner = self.players[pi].id;
                        self.mobs[mi].burn = Some(Burn {
                            owner,
                            until: tick + ms_ticks(def.duration_ms),
                            next: tick + ms_ticks(def.tick_ms),
                            dmg: (wd * 10 / 100).max(1),
                        });
                    }
                    true
                }
                _ => false,
            },
            Kind::DashStrike => match self.mob_slot(target) {
                Some(mi) if self.in_range(pi, mi, def.range) => {
                    let (mx, my) = (self.mobs[mi].x, self.mobs[mi].y);
                    let p = &mut self.players[pi];
                    let d = dist(p.x, p.y, mx, my);
                    if d > 1.6 {
                        p.x = (mx + (p.x - mx) / d * 1.6).clamp(-MAP_HALF, MAP_HALF);
                        p.y = (my + (p.y - my) / d * 1.6).clamp(-MAP_HALF, MAP_HALF);
                    }
                    self.hit_mob_direct(pi, mi, dmg);
                    true
                }
                _ => false,
            },
            Kind::ConeDamage => self.cone_hit(pi, target, def.range, def.area, dmg),
            Kind::SpeedBuff => {
                self.players[pi].speed_until = tick + ms_ticks(def.duration_ms);
                self.notice(
                    pi,
                    0,
                    "Glide: the updraft takes you. Faster for a few breaths.",
                );
                true
            }
            Kind::GroundZone => match self.mob_slot(target) {
                Some(mi) if self.in_range(pi, mi, def.range) => {
                    let (zx, zy) = (self.mobs[mi].x, self.mobs[mi].y);
                    let owner = self.players[pi].id;
                    self.next_fx += 1;
                    let id = FX_BASE + self.next_fx;
                    self.fx.push(Fx {
                        id,
                        owner,
                        x: zx,
                        y: zy,
                        radius: def.area,
                        until: tick + ms_ticks(def.duration_ms),
                        next: tick + ms_ticks(def.tick_ms),
                        every: ms_ticks(def.tick_ms),
                        dmg: (dmg).max(1),
                    });
                    true
                }
                _ => false,
            },
            Kind::DeployTurret => {
                let (owner, x, y, dir) = {
                    let p = &self.players[pi];
                    (p.id, p.x, p.y, p.dir)
                };
                let d = if dir == (0.0, 0.0) { (0.0, 1.0) } else { dir };
                self.turrets.retain(|t| t.owner != owner); // one active turret per engineer
                self.next_fx += 1;
                let id = TURRET_BASE + self.next_fx;
                self.turrets.push(Turret {
                    id,
                    owner,
                    x: (x + d.0 * 3.0).clamp(-MAP_HALF, MAP_HALF),
                    y: (y + d.1 * 3.0).clamp(-MAP_HALF, MAP_HALF),
                    until: tick + ms_ticks(def.duration_ms),
                    next: tick + ms_ticks(def.tick_ms),
                    every: ms_ticks(def.tick_ms),
                    dmg: dmg.max(1),
                    reach: def.area,
                });
                self.notice(pi, 0, "A turret unfolds from your pack and begins to hum.");
                true
            }
            Kind::Repair => {
                let vi = self
                    .by_id
                    .get(&target)
                    .copied()
                    .filter(|&v| self.players[v].alive())
                    .unwrap_or(pi);
                let (cx, cy, cid) = {
                    let p = &self.players[pi];
                    (p.x, p.y, p.id)
                };
                if dist(cx, cy, self.players[vi].x, self.players[vi].y) > def.range {
                    false
                } else {
                    self.players[vi].repair = Some(Repair {
                        caster: cid,
                        cx,
                        cy,
                        until: tick + ms_ticks(def.duration_ms),
                        next: tick + ms_ticks(def.tick_ms),
                        pct: eff_pct,
                    });
                    true
                }
            }
            Kind::Tether => match self.mob_slot(target) {
                Some(mi) if self.in_range(pi, mi, def.range) => {
                    if self.mobs[mi].def.boss || self.mobs[mi].def.level > plevel + 2 {
                        self.notice(pi, 4, "It is too strong to bind.");
                        false
                    } else {
                        self.mobs[mi].tether_until = tick + ms_ticks(def.duration_ms);
                        self.mobs[mi].target = None;
                        self.notice(pi, 0, "The spirit tether holds. It stands, confused.");
                        true
                    }
                }
                _ => false,
            },
            Kind::Shield => {
                let amount = self.players[pi].max_hp() * eff_pct / 100;
                self.players[pi].shield = (amount, tick + ms_ticks(def.duration_ms));
                true
            }
            Kind::Taunt => {
                let (px, py, pid) = {
                    let p = &self.players[pi];
                    (p.x, p.y, p.id)
                };
                for m in self
                    .mobs
                    .iter_mut()
                    .filter(|m| m.hp > 0 && dist(px, py, m.x, m.y) <= def.area)
                {
                    let dur = if m.def.boss {
                        ms_ticks(def.duration_ms).min(TICK_HZ)
                    } else {
                        ms_ticks(def.duration_ms)
                    };
                    m.taunt = Some((pid, tick + dur));
                }
                true
            }
            Kind::Link => {
                let vi = self
                    .by_id
                    .get(&target)
                    .copied()
                    .filter(|&v| v != pi && self.players[v].alive());
                match vi {
                    Some(v)
                        if dist(
                            self.players[pi].x,
                            self.players[pi].y,
                            self.players[v].x,
                            self.players[v].y,
                        ) <= def.range
                            && self.players[pi].hp * 100 > self.players[pi].max_hp() * 25 =>
                    {
                        let cid = self.players[pi].id;
                        self.players[v].link = Some((cid, tick + ms_ticks(def.duration_ms)));
                        self.notice(
                            pi,
                            0,
                            "Bulwark Link: you shoulder a share of your ally's wounds.",
                        );
                        true
                    }
                    _ => false,
                }
            }
            Kind::LineDamage => self.line_hit(pi, target, def.range, dmg),
            Kind::SelfBuff => {
                self.players[pi].overclock_until = tick + OVERCLOCK_TICKS;
                self.notice(pi, 0, "Overclock: the lattice sings. Faster for eight seconds, then the Charge bill arrives.");
                true
            }
            Kind::Todo => false,
        };
        if landed {
            let p = &mut self.players[pi];
            p.resource -= cost;
            if p.penalty_casts > 0 && cost > 0 {
                p.penalty_casts -= 1;
            }
            p.cooldowns[slot] = tick + cd;
            if self.trains_skill(pi, target) {
                self.train_skill(pi, def, slot);
            }
            // Trial steps can ask for a skill by id: the hand, not only the kill.
            let mut events = Vec::new();
            quest::on_cast(&mut self.players[pi].active, skill, &mut events);
            self.apply_events(pi, events);
        }
    }

    /// A use counts toward the skill rank only against a monster of a fitting level (from 5 below to 3 above the caster):
    /// the target itself, or for self and area skills the nearest awake monster within 15 m.
    fn trains_skill(&self, pi: usize, target: u32) -> bool {
        let lvl = self.players[pi].level;
        let fits = |ml: u32| ml + 5 >= lvl && ml <= lvl + 3;
        if let Some(mi) = self.mob_slot(target) {
            return self.mobs[mi].hp > 0 && fits(self.mobs[mi].def.level);
        }
        let p = &self.players[pi];
        self.mobs.iter().any(|m| m.hp > 0 && !m.def.duel && dist(p.x, p.y, m.x, m.y) < 15.0 && fits(m.def.level))
    }

    fn train_skill(&mut self, pi: usize, def: &content::SkillDef, slot: usize) {
        let slot = slot.min(15);
        let before = content::rank_for(self.players[pi].skill_uses[slot]);
        self.players[pi].skill_uses[slot] += 1;
        let after = content::rank_for(self.players[pi].skill_uses[slot]);
        if after > before {
            self.notice(pi, 3, format!("{} reached rank {}!", def.name, after));
            self.send_skills(pi);
        } else if self.players[pi].skill_uses[slot] % 5 == 0 {
            self.send_skills(pi);
        }
    }

    /// Pyre Cleave: everything in a 120 degree cone toward the target, nearest first, up to 5; +30% vs burning.
    fn cone_hit(&mut self, pi: usize, target: u32, range: f32, radius: f32, dmg: u32) -> bool {
        let Some(ti) = self.mob_slot(target) else {
            return false;
        };
        if !self.in_range(pi, ti, range) {
            return false;
        }
        let (px, py) = (self.players[pi].x, self.players[pi].y);
        let (tx, ty) = (self.mobs[ti].x - px, self.mobs[ti].y - py);
        let len = (tx * tx + ty * ty).sqrt().max(0.001);
        let (dx, dy) = (tx / len, ty / len);
        let mut hits: Vec<(f32, usize)> = Vec::new();
        for (mi, m) in self.mobs.iter().enumerate() {
            if m.hp == 0 {
                continue;
            }
            let (rx, ry) = (m.x - px, m.y - py);
            let d = (rx * rx + ry * ry).sqrt();
            if d <= radius && (d < 0.01 || (rx * dx + ry * dy) / d >= 0.5) {
                hits.push((d, mi));
            }
        }
        hits.sort_by(|a, b| a.0.total_cmp(&b.0));
        for &(_, mi) in hits.iter().take(5) {
            let bonus = if self.mobs[mi].burn.is_some() {
                dmg * 130 / 100
            } else {
                dmg
            };
            self.hit_mob_direct(pi, mi, bonus);
        }
        true
    }

    /// Damage dealt by something a player owns (turret, zone, burn). No-op if the owner left.
    fn hit_mob_owner(&mut self, owner: u32, mi: usize, dmg: u32) {
        if let Some(&pi) = self.by_id.get(&owner) {
            self.hit_mob(pi, mi, dmg);
        }
    }

    /// Hits up to LINE_MAX_TARGETS mobs inside a thin rectangle pointing at the target.
    fn line_hit(&mut self, pi: usize, target: u32, range: f32, dmg: u32) -> bool {
        let Some(ti) = self.mob_slot(target) else {
            return false;
        };
        let (px, py) = (self.players[pi].x, self.players[pi].y);
        if !self.in_range(pi, ti, range) {
            return false;
        }
        let (tx, ty) = (self.mobs[ti].x - px, self.mobs[ti].y - py);
        let len = (tx * tx + ty * ty).sqrt().max(0.001);
        let (dx, dy) = (tx / len, ty / len);
        let mut hits: Vec<(f32, usize)> = Vec::new();
        for (mi, m) in self.mobs.iter().enumerate() {
            if m.hp == 0 {
                continue;
            }
            let (rx, ry) = (m.x - px, m.y - py);
            let along = rx * dx + ry * dy;
            let side = (rx * dy - ry * dx).abs();
            if (0.0..=range).contains(&along) && side <= LINE_WIDTH {
                hits.push((along, mi));
            }
        }
        hits.sort_by(|a, b| a.0.total_cmp(&b.0));
        for &(_, mi) in hits.iter().take(LINE_MAX_TARGETS) {
            self.hit_mob_direct(pi, mi, dmg);
        }
        true
    }

    /// Applies player damage to a mob: arena check, aggro, ledger, kill credit, Hit message to the attacker.
    fn hit_mob(&mut self, pi: usize, mi: usize, dmg: u32) {
        let tick = self.tick;
        let pid = self.players[pi].id;
        let race = self.players[pi].race;
        // A pit boss only takes blows from inside its arena, so it cannot be chipped from the far bank.
        if let Some(pit) = self.mobs[mi].def.pit {
            let (hx, hy) = self.mobs[mi].home;
            let (px, py) = (self.players[pi].x, self.players[pi].y);
            if dist(px, py, hx, hy) > pit.arena_radius + ARENA_SLACK {
                if tick >= self.players[pi].arena_warn_at {
                    self.players[pi].arena_warn_at = tick + TICK_HZ * 3;
                    self.notice(pi, 4, "The ground this far out will not carry your blow. Close in on the pit.");
                }
                return;
            }
        }
        let (damage, kill, mob_id) = {
            let m = &mut self.mobs[mi];
            if m.hp == 0 {
                return;
            }
            // Scale on the first blow from a new contributor, not only on the once-a-second tick: a crowd that
            // dumps every ready skill in the same tick would otherwise delete a base-HP boss before the tick
            // ever counted it. Growing first keeps a synchronized alpha strike from skipping the scaling rules.
            if let Some(pit) = m.def.pit {
                if !m.ledger.iter().any(|e| e.id == pid) {
                    let count = (m.ledger.len() as u32 + 1).min(pit.max_participants);
                    let want = m.def.hp.saturating_add(pit.hp_per_player.saturating_mul(count));
                    if want > m.max_hp {
                        m.hp = m.hp.saturating_add(want - m.max_hp).min(want);
                        m.max_hp = want;
                    }
                }
            }
            let damage = dmg.min(m.hp);
            m.hp -= damage;
            match m.ledger.iter_mut().find(|e| e.id == pid) {
                Some(e) => {
                    e.damage += damage as u64;
                    e.hits += 1;
                    e.last_tick = tick;
                }
                None => m.ledger.push(DamageEntry {
                    id: pid,
                    race,
                    damage: damage as u64,
                    hits: 1,
                    last_tick: tick,
                }),
            }
            m.race_damage[race_slot(race)] += damage as u64;
            if m.target.is_none() {
                m.target = Some(pid); // being shot wakes it up
            }
            let kill = m.hp == 0;
            if kill {
                m.target = None;
                m.state = 0;
                m.burn = None;
                if !m.add && !m.wave {
                    m.respawn_at = Some(tick + m.def.respawn_secs as u64 * TICK_HZ);
                }
            }
            (damage, kill, m.id)
        };
        self.push(
            pi,
            ServerMsg::Hit {
                attacker: pid,
                target: mob_id,
                damage,
                kill,
            },
        );
        if kill {
            self.credit_kill(pi, mi);
        }
    }

    fn credit_kill(&mut self, killer: usize, mi: usize) {
        let (kind, def, boss, ledger, race_damage, participants, max_hp) = {
            let m = &mut self.mobs[mi];
            let ledger = std::mem::take(&mut m.ledger);
            let race_damage = m.race_damage;
            let (participants, max_hp) = (m.participants, m.max_hp);
            m.race_damage = [0; RACE_SLOTS];
            m.participants = 0;
            m.recount_at = 0;
            (m.kind, m.def, m.def.boss, ledger, race_damage, participants, max_hp)
        };
        // Bosses credit everyone who hurt them; normal mobs credit the killer only.
        let mut recipients: Vec<usize> = vec![killer];
        if boss {
            for entry in &ledger {
                if let Some(&pi) = self.by_id.get(&entry.id) {
                    if pi != killer && !recipients.contains(&pi) {
                        recipients.push(pi);
                    }
                }
            }
            for m in self.mobs.iter_mut().filter(|m| m.add) {
                m.hp = 0; // the adds fade with their master
                m.target = None;
            }
        }
        for &pi in &recipients {
            let name = def.name;
            self.notice(pi, 0, format!("{name} defeated."));
            self.grant_xp(pi, def.xp, def.level);
            if def.level + 5 >= self.players[pi].level {
                self.players[pi].road_kills = self.players[pi].road_kills.saturating_add(1);
                self.spirit_on_kill(pi, def.level);
            }
            self.train_weapon(pi, def);
            // Pit bosses pay one loot pool among all contributors; a normal mob pays the killer.
            if def.pit.is_none() {
                self.roll_drop(pi, def);
            }
            self.quest_kill(pi, kind);
        }
        if let Some(pit) = def.pit {
            self.pit_loot(def, pit, &ledger, race_damage, participants, max_hp);
        }
        self.party_credit(killer, kind, def, &recipients);
    }

    /// One loot pool for a pit boss (docs/design/world-structure.md §5): people first, then shares, with a floor,
    /// a consolation for everyone who qualifies, and a bad-luck rare that is guaranteed within a few kills.
    fn pit_loot(
        &mut self,
        def: &MobDef,
        pit: zone::PitDef,
        ledger: &[DamageEntry],
        race_damage: [u64; RACE_SLOTS],
        participants: u32,
        max_hp: u32,
    ) {
        let total: u64 = race_damage.iter().sum();
        let mut qualified: Vec<u32> = Vec::new();
        let add_qualified = |q: &mut Vec<u32>, id: u32| {
            if !q.contains(&id) {
                q.push(id);
            }
        };
        for e in ledger {
            if total > 0 && e.damage * 10_000 >= total * pit.min_share_bp as u64 {
                add_qualified(&mut qualified, e.id);
            }
        }
        // The top dealer of every people always qualifies, so one people's turnout cannot shut the other out.
        for slot in 0..RACE_SLOTS {
            if let Some(e) = ledger
                .iter()
                .filter(|e| race_slot(e.race) == slot)
                .max_by_key(|e| e.damage)
            {
                add_qualified(&mut qualified, e.id);
            }
        }
        // A consolation for every qualifier who is still here to take it.
        let grain = story::MUSTIKA_GRAIN;
        for &id in &qualified {
            if let Some(&pi) = self.by_id.get(&id) {
                self.mint_kepeng(pi, (def.level as u64) * 120, "pit consolation");
                self.add_item_why(pi, grain, 1, "pit consolation");
            }
        }
        // Rares from the share-weighted pool, without replacement.
        let mut awarded: Vec<u32> = Vec::new();
        let mut pool: Vec<(u64, u32)> = ledger
            .iter()
            .filter(|e| qualified.contains(&e.id))
            .map(|e| (e.damage.max(1), e.id))
            .collect();
        for _ in 0..pit.rare_slots {
            if pool.is_empty() {
                break;
            }
            let total_w: u64 = pool.iter().map(|x| x.0).sum();
            let mut pick = self.roll64(total_w.max(1));
            let mut idx = 0;
            for (i, &(w, _)) in pool.iter().enumerate() {
                if pick < w {
                    idx = i;
                    break;
                }
                pick -= w;
            }
            let id = pool.remove(idx).1;
            if self.award_pit_rare(def, id) {
                awarded.push(id);
            }
        }
        // Bonus rares to the highest hit counts (consistency, not raw damage).
        let mut by_hits: Vec<(u32, u32)> = ledger.iter().map(|e| (e.hits, e.id)).collect();
        by_hits.sort_by(|a, b| b.0.cmp(&a.0));
        let bonus: Vec<u32> = by_hits
            .iter()
            .map(|&(_, id)| id)
            .filter(|id| qualified.contains(id) && !awarded.contains(id))
            .take(pit.bonus_slots as usize)
            .collect();
        for id in bonus {
            if self.award_pit_rare(def, id) {
                awarded.push(id);
            }
        }
        // Bad luck: a qualifier who has missed `bad_luck_kills` kills in a row is guaranteed one beyond the slots.
        for &id in &qualified {
            let Some(&pi) = self.by_id.get(&id) else { continue };
            if self.players[pi].pit_luck + 1 >= pit.bad_luck_kills as u16 {
                self.players[pi].pit_luck = 0;
                if !awarded.contains(&id) && self.award_pit_rare(def, id) {
                    awarded.push(id);
                }
            } else {
                self.players[pi].pit_luck += 1;
            }
        }
        tracing::info!(
            "pit kill zone={} kind={} level={} participants={} max_hp={} contributors={} qualifiers={} rares={}",
            self.zone.name,
            def.id,
            def.level,
            participants,
            max_hp,
            ledger.len(),
            qualified.len(),
            awarded.len()
        );
    }

    /// Gives one pit rare from the recipient's own people band; returns false when no piece exists for that band.
    fn award_pit_rare(&mut self, def: &MobDef, id: u32) -> bool {
        let Some(&pi) = self.by_id.get(&id) else {
            return false;
        };
        let race = self.players[pi].race;
        let pick = self.roll64((9 * gear::WT_COUNT) as u64) as u32;
        match gear::drop_for(race, def.level, pick) {
            Some(item) => {
                self.add_item_why(pi, item, 1, "pit rare");
                true
            }
            None => {
                self.add_item_why(pi, story::MUSTIKA_GRAIN, 2, "pit rare (no piece)");
                false
            }
        }
    }

    /// Kills count toward quests for the killer and nearby party members alike (docs/design/party.md).
    fn quest_kill(&mut self, pi: usize, kind: u16) {
        let mut events = Vec::new();
        let mut rolls: Vec<u32> = (0..4).map(|_| self.roll()).collect();
        let mut roll = || rolls.pop().unwrap_or(99);
        quest::on_kill(&mut self.players[pi].active, kind, &mut roll, &mut events);
        self.apply_events(pi, events);
    }

    /// Party members near the kill share its XP and quest credit; loot, weapon mastery and the road trial stay with
    /// the killer (and with whoever else already earned the blow, such as a boss's other damagers).
    fn party_credit(&mut self, killer: usize, kind: u16, def: &MobDef, already: &[usize]) {
        let Some(pp) = self.party_of(self.players[killer].id) else { return };
        let (kx, ky) = (self.players[killer].x, self.players[killer].y);
        let ids = self.parties[pp].members.clone();
        let shared: Vec<usize> = ids
            .iter()
            .filter_map(|&id| self.pi_of(id))
            .filter(|&pi| pi != killer && !already.contains(&pi) && self.players[pi].alive())
            .filter(|&pi| {
                let p = &self.players[pi];
                dist(kx, ky, p.x, p.y) <= PARTY_SHARE_RANGE
            })
            .collect();
        for pi in shared {
            self.notice(pi, 0, format!("{} defeated.", def.name));
            self.grant_xp(pi, def.xp, def.level);
            if def.level + 5 >= self.players[pi].level {
                self.spirit_on_kill(pi, def.level);
            }
            self.quest_kill(pi, kind);
        }
    }

    /// Incoming damage to a player: shield absorbs first, then Bulwark Link sends 30% to the linked caster.
    fn damage_player(&mut self, pi: usize, dmg: u32, attacker: u32) {
        let tick = self.tick;
        if !self.players[pi].alive() {
            return;
        }
        // Armor: each point of defense trims incoming damage (100 / (100 + defense)), never below 1.
        let defense = self.players[pi].defense();
        let mut dmg = if defense > 0 {
            (dmg * 100 / (100 + defense)).max(1)
        } else {
            dmg
        };
        {
            let p = &mut self.players[pi];
            if p.shield.1 > tick && p.shield.0 > 0 {
                let absorbed = dmg.min(p.shield.0);
                p.shield.0 -= absorbed;
                dmg -= absorbed;
            }
        }
        if let Some((cid, until)) = self.players[pi].link {
            if until > tick {
                if let Some(&ci) = self.by_id.get(&cid) {
                    if ci != pi && self.players[ci].alive() {
                        let shared = dmg * 30 / 100;
                        dmg -= shared;
                        self.hurt_player(ci, shared, attacker);
                    }
                }
            }
        }
        // Dwadasa intercedes before the blow lands, on the same damage the player would otherwise take.
        let dmg = self.spirit_ward(pi, dmg);
        self.hurt_player(pi, dmg, attacker);
    }

    /// Applies final damage. Duel opponents never kill: HP is floored at 1 while they fight.
    fn hurt_player(&mut self, pi: usize, dmg: u32, attacker: u32) {
        let tick = self.tick;
        let floor = match self.mob_slot(attacker) {
            Some(mi) if self.mobs[mi].def.duel => 1,
            _ => 0,
        };
        let (pid, died, taken) = {
            let p = &mut self.players[pi];
            if !p.alive() {
                return;
            }
            let d = dmg.min(p.hp.saturating_sub(floor));
            p.hp -= d;
            p.last_hurt = tick;
            let died = p.hp == 0;
            if died {
                p.dead_until = Some(tick + RESPAWN_TICKS);
                p.dir = (0.0, 0.0);
                p.talking = None;
            }
            (p.id, died, d)
        };
        self.push(
            pi,
            ServerMsg::Hit {
                attacker,
                target: pid,
                damage: taken,
                kill: died,
            },
        );
        if self.players[pi].channel.take().is_some() {
            self.push(pi, ServerMsg::Channel { secs: 0 });
            self.notice(pi, 4, "The thread is lost. Begin again.");
        }
        if died {
            self.push(pi, ServerMsg::Died { respawn_secs: 3 });
            self.notice(
                pi,
                4,
                "You fall. The lamp of the reach will carry you back.",
            );
            self.spirit_on_death(pi);
        }
    }

    // ------------------------------------------------------------------ progression

    fn grant_xp(&mut self, pi: usize, xp: u32, mob_level: u32) {
        let (level, max_level) = (self.players[pi].level, story::MAX_LEVEL);
        if level >= max_level {
            return;
        }
        let over = level.saturating_sub(mob_level);
        let pct = 100u32.saturating_sub(12 * over).max(10);
        self.add_xp(pi, (xp * pct / 100).max(1));
    }

    fn add_xp(&mut self, pi: usize, xp: u32) {
        // Test mode only: LEMURIAN_GM multiplies every award so a verification bot does not spend its run
        // grinding levels the line gates on. Default 1 (off).
        self.players[pi].xp += xp.saturating_mul(self.gm_xp);
        loop {
            let (lvl, total) = (self.players[pi].level, self.players[pi].xp);
            let Some(&need) = story::XP_TO_LEVEL.get(lvl as usize) else {
                break;
            };
            if total < need {
                break;
            }
            self.players[pi].level += 1;
            let nl = lvl + 1;
            self.players[pi].hp = self.players[pi].max_hp();
            self.players[pi].resource = self.players[pi].max_fp();
            self.notice(pi, 3, format!("Level {nl}!"));
            let class = self.players[pi].class;
            for s in content::SKILLS
                .iter()
                .filter(|s| s.job == content::base_job(class) && s.level == nl && s.kind != Kind::Todo)
            {
                self.notice(pi, 3, format!("New skill: {}", s.name));
            }
            self.send_markers(pi);
        }
    }

    fn add_item(&mut self, pi: usize, item: u32, count: u32) {
        self.add_item_why(pi, item, count, "loot");
    }

    /// `why` is the ledger reason when the item is Mustika Grain; every other stack uses the item journal only.
    fn add_item_why(&mut self, pi: usize, item: u32, count: u32, why: &str) {
        let Some(def) = story::item(item) else { return };
        let smax = story::stack_max(def);
        let mut left = count;
        let cap = self.players[pi].bag_capacity();
        {
            let p = &mut self.players[pi];
            // fill stacks that have room, then open new slots while the bags have space
            for st in p.items.iter_mut() {
                if st.id == item && st.count < smax && left > 0 {
                    let put = (smax - st.count).min(left);
                    st.count += put;
                    left -= put;
                }
            }
            while left > 0 && p.items.len() < cap {
                let put = smax.min(left);
                p.push_item(item, put, 0);
                left -= put;
            }
        }
        if left == count {
            self.notice(pi, 4, format!("Your bags are full: {} was left behind.", def.name));
            return;
        }
        if left > 0 {
            self.notice(pi, 4, format!("Your bags are full: some {} was left behind.", def.name));
        }
        if item == story::MUSTIKA_GRAIN && left < count {
            let id = self.players[pi].id;
            self.ledger.credit(id, Currency::Grain, (count - left) as u64, why);
        }
        self.notice(pi, 1, format!("Received: {}", def.name));
        self.send_inventory(pi);
        // Onboarding: a new piece goes straight on if its slot is empty and you can use it.
        if def.slot != gear::SLOT_NONE {
            self.equip(pi, item, true);
        }
    }

    /// Use the consumable in bag slot `slot`: heals or restores, with a short cooldown per kind (hp, fp, energy).
    fn use_item(&mut self, pi: usize, slot: usize) {
        let tick = self.tick;
        let Some(st) = self.players[pi].items.get(slot).copied() else { return };
        let (id, n) = (st.id, st.count);
        let Some(def) = story::item(id) else { return };
        if def.use_hp + def.use_fp + def.use_energy == 0 {
            return;
        }
        let kinds = [(def.use_hp, 0usize), (def.use_fp, 1), (def.use_energy, 2)];
        let p = &self.players[pi];
        if kinds.iter().any(|&(v, k)| v > 0 && tick < p.potion_cd[k]) {
            self.notice(pi, 4, "Not yet: the last one is still taking effect.".to_string());
            return;
        }
        let useful = (def.use_hp > 0 && p.hp < p.max_hp())
            || (def.use_fp > 0 && p.resource < p.max_fp())
            || (def.use_energy > 0 && p.energy < ENERGY_MAX - 0.5);
        if !useful {
            self.notice(pi, 4, format!("{} would be wasted right now.", def.name));
            return;
        }
        let p = &mut self.players[pi];
        p.hp = (p.hp + def.use_hp).min(p.max_hp());
        p.resource = (p.resource + def.use_fp).min(p.max_fp());
        if def.use_energy > 0 {
            p.energy = (p.energy + def.use_energy as f32).min(ENERGY_MAX);
            if p.exhausted && p.energy >= EXHAUST_RECOVER {
                p.exhausted = false;
            }
        }
        for &(v, k) in &kinds {
            if v > 0 {
                p.potion_cd[k] = tick + POTION_COOLDOWN_TICKS;
            }
        }
        if n <= 1 {
            p.items.remove(slot);
        } else {
            p.items[slot].count = n - 1;
        }
        self.notice(pi, 0, format!("Used: {}", def.name));
        self.send_inventory(pi);
        self.send_grades(pi);
    }

    /// Wire entry point: use the bag entry named by `uid`.
    fn use_item_uid(&mut self, pi: usize, uid: u32) {
        let Some(idx) = self.players[pi].uid_index(uid) else { return };
        self.use_item(pi, idx);
    }

    fn send_wallet(&mut self, pi: usize) {
        let kepeng = self.players[pi].kepeng;
        self.push(pi, ServerMsg::Wallet { kepeng });
    }

    /// Money enters the world (monster purses, quest rewards, trader purchases of loot).
    fn mint_kepeng(&mut self, pi: usize, n: u64, why: &str) {
        if n == 0 {
            return;
        }
        self.players[pi].kepeng += n;
        self.kepeng_minted += n;
        let id = self.players[pi].id;
        self.ledger.credit(id, Currency::Kepeng, n, why);
        tracing::debug!("kepeng +{n} to {id} ({why})");
        self.send_wallet(pi);
    }

    /// Money leaves the world (shop purchases). False when the character cannot pay: nothing changes then.
    fn burn_kepeng(&mut self, pi: usize, n: u64, why: &str) -> bool {
        if self.players[pi].kepeng < n {
            return false;
        }
        self.players[pi].kepeng -= n;
        self.kepeng_burned += n;
        let id = self.players[pi].id;
        self.ledger.debit(id, Currency::Kepeng, n, why);
        tracing::debug!("kepeng -{n} from {id} ({why})");
        self.send_wallet(pi);
        true
    }

    /// Would `count` of `item` fit into the bags right now (no change made)?
    fn can_fit(&self, pi: usize, item: u32, count: u32) -> bool {
        let Some(def) = story::item(item) else { return false };
        let smax = story::stack_max(def);
        let p = &self.players[pi];
        let room: u32 = p.items.iter().filter(|s| s.id == item && s.count < smax).map(|s| smax - s.count).sum();
        let free = p.bag_capacity().saturating_sub(p.items.len()) as u32;
        count <= room + free * smax
    }

    // ------------------------------------------------------------------ player trading

    fn pi_of(&self, id: u32) -> Option<usize> {
        self.by_id.get(&id).copied()
    }

    /// Alive and able to trade: a dead body can neither give nor receive.
    fn trade_ready(&self, pi: usize) -> bool {
        self.players[pi].dead_until.is_none()
    }

    fn trade_at(&self, id: u32) -> Option<usize> {
        self.trades.iter().position(|t| t.a == id || t.b == id)
    }

    /// Can two players open a trade right now (both alive, both free, within reach)?
    fn trade_pair_ok(&self, ia: usize, ib: usize) -> Result<(), &'static str> {
        if ia == ib {
            return Err("You cannot trade with yourself.");
        }
        if !self.trade_ready(ia) || !self.trade_ready(ib) {
            return Err("A dead body cannot trade.");
        }
        if self.trade_at(self.players[ia].id).is_some() || self.trade_at(self.players[ib].id).is_some() {
            return Err("One of you is already trading.");
        }
        let (a, b) = (&self.players[ia], &self.players[ib]);
        if dist(a.x, a.y, b.x, b.y) > TRADE_LEAVE_RANGE {
            return Err("You are too far apart to trade.");
        }
        Ok(())
    }

    fn trade_invite(&mut self, id: u32, target: u32) {
        let Some(pi) = self.pi_of(id) else { return };
        let Some(ti) = self.pi_of(target) else {
            self.notice(pi, 4, "No such character is here.");
            return;
        };
        if let Err(why) = self.trade_pair_ok(pi, ti) {
            self.notice(pi, 4, why);
            return;
        }
        let (px, py) = (self.players[pi].x, self.players[pi].y);
        let (tx, ty) = (self.players[ti].x, self.players[ti].y);
        if dist(px, py, tx, ty) > TRADE_RANGE {
            self.notice(pi, 4, "Step a little closer to trade.");
            return;
        }
        if self.invites.iter().any(|v| v.from == id && v.to == target) {
            return; // already asked; a repeated packet changes nothing
        }
        self.invites.push(Invite { from: id, to: target, at: self.tick });
        let from_name = self.players[pi].name.clone();
        let target_name = self.players[ti].name.clone();
        self.push(ti, ServerMsg::TradeInvite { from: id, name: from_name });
        self.notice(pi, 0, format!("Trade request sent to {target_name}."));
    }

    fn trade_accept(&mut self, id: u32, from: u32) {
        let Some(pi) = self.pi_of(id) else { return };
        // An invitation only exists while it is fresh; accepting anything else is ignored.
        let fresh = |v: &Invite| v.from == from && v.to == id && self.tick < v.at + INVITE_TICKS;
        let Some(pos) = self.invites.iter().position(fresh) else { return };
        self.invites.remove(pos);
        let Some(fi) = self.pi_of(from) else { return };
        if let Err(why) = self.trade_pair_ok(fi, pi) {
            self.notice(pi, 4, why);
            return;
        }
        self.trades.push(Trade {
            a: from,
            b: id,
            a_items: Vec::new(),
            b_items: Vec::new(),
            a_kepeng: 0,
            b_kepeng: 0,
            a_ok: false,
            b_ok: false,
            opened: self.tick,
        });
        self.send_trade_state(self.trades.len() - 1);
    }

    /// Both sides' view of the trade window. Any change is followed by this call, so each end always sees the
    /// offer exactly as the server holds it.
    fn send_trade_state(&mut self, ti: usize) {
        let Some(t) = self.trades.get(ti) else { return };
        let (a, b, a_ok, b_ok, a_kepeng, b_kepeng) = (t.a, t.b, t.a_ok, t.b_ok, t.a_kepeng, t.b_kepeng);
        let Some(ia) = self.pi_of(a) else { return };
        let Some(ib) = self.pi_of(b) else { return };
        let (a_name, b_name) = (self.players[ia].name.clone(), self.players[ib].name.clone());
        let a_lines = self.trade_lines(ia, &self.trades[ti].a_items);
        let b_lines = self.trade_lines(ib, &self.trades[ti].b_items);
        self.push(ia, ServerMsg::TradeState {
            with: b,
            with_name: b_name,
            mine: a_lines.clone(),
            theirs: b_lines.clone(),
            mine_kepeng: a_kepeng,
            theirs_kepeng: b_kepeng,
            mine_ok: a_ok,
            theirs_ok: b_ok,
        });
        self.push(ib, ServerMsg::TradeState {
            with: a,
            with_name: a_name,
            mine: b_lines,
            theirs: a_lines,
            mine_kepeng: b_kepeng,
            theirs_kepeng: a_kepeng,
            mine_ok: b_ok,
            theirs_ok: a_ok,
        });
    }

    fn trade_lines(&self, pi: usize, uids: &[u32]) -> Vec<TradeLine> {
        let p = &self.players[pi];
        uids.iter()
            .filter_map(|&uid| {
                let s = p.items.iter().find(|s| s.uid == uid)?;
                Some(TradeLine { uid, id: s.id, count: s.count, grade: s.grade })
            })
            .collect()
    }

    fn trade_offer(&mut self, id: u32, uid: u32) {
        let Some(ti) = self.trade_at(id) else { return };
        let Some(pi) = self.pi_of(id) else { return };
        let found = {
            let p = &self.players[pi];
            p.items.iter().find(|s| s.uid == uid).map(|s| (s.id, p.equip_uid.contains(&uid)))
        };
        let Some((def, worn)) = found else { return };
        if worn {
            self.notice(pi, 4, "Take that piece off before you offer it.");
            return;
        }
        if story::item(def).is_some_and(|d| d.quest_item) {
            self.notice(pi, 4, "A quest piece cannot be traded.");
            return;
        }
        let side = &mut self.trades[ti];
        let mine = if side.a == id { &mut side.a_items } else { &mut side.b_items };
        if mine.len() >= TRADE_SLOTS {
            self.notice(pi, 4, format!("A trade holds at most {TRADE_SLOTS} pieces a side."));
            return;
        }
        if mine.contains(&uid) {
            return;
        }
        mine.push(uid);
        side.a_ok = false;
        side.b_ok = false;
        self.send_trade_state(ti);
    }

    fn trade_withdraw(&mut self, id: u32, uid: u32) {
        let Some(ti) = self.trade_at(id) else { return };
        let side = &mut self.trades[ti];
        let mine = if side.a == id { &mut side.a_items } else { &mut side.b_items };
        let Some(pos) = mine.iter().position(|&u| u == uid) else { return };
        mine.remove(pos);
        side.a_ok = false;
        side.b_ok = false;
        self.send_trade_state(ti);
    }

    fn trade_kepeng(&mut self, id: u32, amount: u64) {
        let Some(ti) = self.trade_at(id) else { return };
        let Some(pi) = self.pi_of(id) else { return };
        let amount = amount.min(self.players[pi].kepeng);
        let side = &mut self.trades[ti];
        if side.a == id {
            side.a_kepeng = amount;
        } else {
            side.b_kepeng = amount;
        }
        side.a_ok = false;
        side.b_ok = false;
        self.send_trade_state(ti);
    }

    fn trade_lock(&mut self, id: u32, on: bool) {
        let Some(ti) = self.trade_at(id) else { return };
        let side = &mut self.trades[ti];
        if side.a == id {
            side.a_ok = on;
        } else {
            side.b_ok = on;
        }
        if self.trades[ti].a_ok && self.trades[ti].b_ok {
            self.trade_commit(ti);
        } else {
            self.send_trade_state(ti);
        }
    }

    fn trade_cancel(&mut self, id: u32) {
        if let Some(ti) = self.trade_at(id) {
            self.close_trade(ti, 0, "The trade was cancelled.");
            return;
        }
        // Also declines or retracts a request: drop every invitation naming this player.
        self.invites.retain(|v| v.from != id && v.to != id);
    }

    fn close_trade(&mut self, ti: usize, result: u8, text: &str) {
        if ti >= self.trades.len() {
            return;
        }
        let t = self.trades.remove(ti);
        for id in [t.a, t.b] {
            if let Some(pi) = self.pi_of(id) {
                self.push(pi, ServerMsg::TradeClosed { result, text: text.to_string() });
            }
        }
    }

    // ------------------------------------------------------------------ parties

    /// The open party this character belongs to, if any.
    fn party_of(&self, id: u32) -> Option<usize> {
        let slot = self.players[self.pi_of(id)?].party;
        (slot != 0).then(|| slot as usize - 1)
    }

    /// Send the roster to every member, with live HP. An empty roster is how the client learns it is out.
    fn send_party(&mut self, pp: usize) {
        let Some(party) = self.parties.get(pp) else { return };
        let (leader, ids) = (party.leader, party.members.clone());
        let members: Vec<PartyMember> = ids
            .iter()
            .filter_map(|&id| {
                let pi = self.pi_of(id)?;
                let p = &self.players[pi];
                Some(PartyMember {
                    id,
                    name: p.name.clone(),
                    hp: p.hp.min(u16::MAX as u32) as u16,
                    max_hp: p.max_hp().min(u16::MAX as u32) as u16,
                    level: p.level.min(255) as u8,
                    class: p.class.min(255) as u8,
                })
            })
            .collect();
        for id in ids {
            if let Some(pi) = self.pi_of(id) {
                self.push(pi, ServerMsg::PartyState { leader, members: members.clone() });
            }
        }
    }

    fn party_invite(&mut self, id: u32, target: u32) {
        let Some(pi) = self.pi_of(id) else { return };
        let Some(ti) = self.pi_of(target) else {
            self.notice(pi, 4, "No such character is here.");
            return;
        };
        if pi == ti {
            self.notice(pi, 4, "You cannot invite yourself.");
            return;
        }
        if !self.players[ti].alive() {
            self.notice(pi, 4, "A dead body cannot join a party.");
            return;
        }
        if self.players[ti].party != 0 {
            self.notice(pi, 4, "They are already in a party.");
            return;
        }
        if let Some(pp) = self.party_of(id) {
            let party = &self.parties[pp];
            if party.leader != id {
                self.notice(pi, 4, "Only the party leader can invite.");
                return;
            }
            if party.members.len() >= PARTY_MAX {
                self.notice(pi, 4, "Your party is full.");
                return;
            }
        }
        if self.party_invites.iter().any(|v| v.from == id && v.to == target) {
            return; // already asked; a repeated packet changes nothing
        }
        self.party_invites.push(Invite { from: id, to: target, at: self.tick });
        let from_name = self.players[pi].name.clone();
        let target_name = self.players[ti].name.clone();
        self.push(ti, ServerMsg::PartyInvite { from: id, name: from_name });
        self.notice(pi, 0, format!("Party invitation sent to {target_name}."));
    }

    fn party_accept(&mut self, id: u32, from: u32) {
        let Some(pi) = self.pi_of(id) else { return };
        // An invitation only exists while it is fresh; accepting anything else is ignored.
        let fresh = |v: &Invite| v.from == from && v.to == id && self.tick < v.at + PARTY_INVITE_TICKS;
        let Some(pos) = self.party_invites.iter().position(fresh) else { return };
        self.party_invites.remove(pos);
        let Some(fi) = self.pi_of(from) else { return };
        if self.players[pi].party != 0 {
            self.notice(pi, 4, "Leave your party before joining another.");
            return;
        }
        if !self.players[pi].alive() || !self.players[fi].alive() {
            return;
        }
        let pp = self.players[fi].party;
        if pp == 0 {
            self.parties.push(Party { leader: from, members: vec![from, id] });
            let slot = self.parties.len() as u32;
            self.players[fi].party = slot;
            self.players[pi].party = slot;
        } else {
            let idx = pp as usize - 1;
            let open = match self.parties.get(idx) {
                Some(p) => p.leader == from && p.members.len() < PARTY_MAX && !p.members.contains(&id),
                None => false,
            };
            if !open {
                self.notice(pi, 4, "That party can no longer take you.");
                return;
            }
            self.parties[idx].members.push(id);
            self.players[pi].party = pp;
        }
        let slot = self.players[pi].party;
        self.send_party(slot as usize - 1);
        let (invited, leader) = (self.players[pi].name.clone(), self.players[fi].name.clone());
        self.notice(pi, 0, format!("You join {leader}'s party."));
        self.notice(fi, 0, format!("{invited} joins your party."));
    }

    /// Take `id` out of its party, if it is in one. Emptying a party removes it; a leaving leader hands the party
    /// to the first remaining member.
    fn party_leave(&mut self, id: u32) {
        let Some(pi) = self.pi_of(id) else { return };
        let slot = self.players[pi].party;
        if slot == 0 {
            return;
        }
        self.players[pi].party = 0;
        self.party_invites.retain(|v| v.from != id && v.to != id);
        let pp = slot as usize - 1;
        if let Some(p) = self.parties.get_mut(pp) {
            p.members.retain(|&m| m != id);
            if p.leader == id {
                p.leader = p.members.first().copied().unwrap_or(0);
            }
        }
        if self.parties.get(pp).is_some_and(|p| p.members.is_empty()) {
            self.parties.swap_remove(pp);
            // The last party moved into the freed slot; its members' saved indices must follow it.
            if let Some(ids) = self.parties.get(pp).map(|p| p.members.clone()) {
                for m in ids {
                    if let Some(mi) = self.pi_of(m) {
                        self.players[mi].party = pp as u32 + 1;
                    }
                }
            }
        } else {
            self.send_party(pp);
        }
        if let Some(mi) = self.pi_of(id) {
            self.push(mi, ServerMsg::PartyState { leader: 0, members: Vec::new() });
        }
    }

    /// Expire invitations whose pair is gone. Freshness is checked on accept; this only bounds the list.
    fn trim_parties(&mut self, tick: u64) {
        self.party_invites.retain(|v| tick < v.at + PARTY_INVITE_TICKS);
        if self.party_invites.is_empty() {
            return;
        }
        let invites = std::mem::take(&mut self.party_invites);
        for v in invites {
            if self.pi_of(v.from).is_some() && self.pi_of(v.to).is_some() {
                self.party_invites.push(v);
            }
        }
    }

    /// Room for `incoming` after `outgoing` leaves. Stacks already in the bag are used first, then free slots.
    fn fits_after(&self, pi: usize, outgoing: &[u32], incoming: &[(u32, u32)]) -> bool {
        let p = &self.players[pi];
        let remaining: Vec<&ItemStack> = p.items.iter().filter(|s| !outgoing.contains(&s.uid)).collect();
        let mut free = p.bag_capacity().saturating_sub(remaining.len()) as u32;
        let mut room: HashMap<u32, u32> = HashMap::new();
        for s in remaining {
            if let Some(d) = story::item(s.id) {
                let smax = story::stack_max(d);
                if s.count < smax {
                    *room.entry(s.id).or_insert(0) += smax - s.count;
                }
            }
        }
        for &(def, count) in incoming {
            let Some(d) = story::item(def) else { return false };
            let smax = story::stack_max(d);
            let mut left = count;
            let reuse = room.get(&def).copied().unwrap_or(0).min(left);
            left -= reuse;
            room.insert(def, room.get(&def).copied().unwrap_or(0) - reuse);
            if left > 0 {
                let need = left.div_ceil(smax);
                if need > free {
                    return false;
                }
                free -= need;
            }
        }
        true
    }

    /// Both sides locked: validate the whole swap, then move everything at once. A failure leaves the trade open
    /// with both locks cleared, no money and no item moved.
    fn trade_commit(&mut self, ti: usize) {
        let (id_a, id_b, a_items, b_items, a_kepeng, b_kepeng) = {
            let t = &self.trades[ti];
            (t.a, t.b, t.a_items.clone(), t.b_items.clone(), t.a_kepeng, t.b_kepeng)
        };
        let (Some(ia), Some(ib)) = (self.pi_of(id_a), self.pi_of(id_b)) else {
            self.close_trade(ti, 0, "The trade partner left.");
            return;
        };
        if !self.trade_ready(ia) || !self.trade_ready(ib) {
            self.close_trade(ti, 2, "A dead body cannot trade.");
            return;
        }
        let (pa, pb) = (&self.players[ia], &self.players[ib]);
        if dist(pa.x, pa.y, pb.x, pb.y) > TRADE_LEAVE_RANGE {
            self.close_trade(ti, 2, "You are too far apart; the trade was refused.");
            return;
        }
        // Every offered piece must still be where it was when it was offered.
        let still_ok = |pi: usize, uids: &[u32]| -> bool {
            let p = &self.players[pi];
            uids.iter().all(|&u| p.items.iter().any(|s| s.uid == u) && !p.equip_uid.contains(&u))
        };
        if !still_ok(ia, &a_items) || !still_ok(ib, &b_items) {
            self.trades[ti].a_ok = false;
            self.trades[ti].b_ok = false;
            self.send_trade_state(ti);
            return;
        }
        if self.players[ia].kepeng < a_kepeng || self.players[ib].kepeng < b_kepeng {
            self.trades[ti].a_ok = false;
            self.trades[ti].b_ok = false;
            self.send_trade_state(ti);
            return;
        }
        let incoming_for_b: Vec<(u32, u32)> = self.picking(ia, &a_items);
        let incoming_for_a: Vec<(u32, u32)> = self.picking(ib, &b_items);
        if !self.fits_after(ib, &b_items, &incoming_for_b) || !self.fits_after(ia, &a_items, &incoming_for_a) {
            self.close_trade(ti, 2, "One bag has no room; the trade was refused.");
            return;
        }

        self.next_trade += 1;
        let trade_id = self.next_trade;
        let moved_ab = self.move_offered(ia, ib, &a_items, trade_id);
        let moved_ba = self.move_offered(ib, ia, &b_items, trade_id);
        self.transfer_kepeng(ia, ib, a_kepeng, trade_id);
        self.transfer_kepeng(ib, ia, b_kepeng, trade_id);

        // The window is done; tell both ends before the fresh inventories so their bags are not shown stale.
        self.close_trade(ti, 1, "The trade is done.");
        for pi in [ia, ib] {
            self.send_inventory(pi);
            self.send_grades(pi);
            self.send_wallet(pi);
        }
        tracing::info!(
            "trade {trade_id}: {} gave {} pieces and {} kepeng, {} gave {} pieces and {} kepeng",
            id_a, moved_ab.len(), a_kepeng, id_b, moved_ba.len(), b_kepeng
        );
    }

    fn picking(&self, pi: usize, uids: &[u32]) -> Vec<(u32, u32)> {
        let p = &self.players[pi];
        uids.iter().filter_map(|&u| p.items.iter().find(|s| s.uid == u).map(|s| (s.id, s.count))).collect()
    }

    /// Move the named uids from `from` into `to` (fresh uids), journaling each half. Returns what moved.
    fn move_offered(&mut self, from: usize, to: usize, uids: &[u32], trade_id: u64) -> Vec<TradeLine> {
        let mut moved = Vec::new();
        for &uid in uids {
            let Some(idx) = self.players[from].uid_index(uid) else { continue };
            let s = self.players[from].items.remove(idx);
            let new_uid = self.players[to].push_item(s.id, s.count, s.grade);
            let (id_from, id_to) = (self.players[from].id, self.players[to].id);
            self.ledger.pass(trade_id, id_from, uid, id_to, new_uid, s.id);
            moved.push(TradeLine { uid: new_uid, id: s.id, count: s.count, grade: s.grade });
        }
        moved
    }

    fn transfer_kepeng(&mut self, from: usize, to: usize, amount: u64, trade_id: u64) {
        if amount == 0 || self.players[from].kepeng < amount {
            return;
        }
        self.players[from].kepeng -= amount;
        self.players[to].kepeng += amount;
        let (id_from, id_to) = (self.players[from].id, self.players[to].id);
        let why = format!("trade:{trade_id}");
        self.ledger.debit(id_from, Currency::Kepeng, amount, &why);
        self.ledger.credit(id_to, Currency::Kepeng, amount, &why);
    }

    /// Expire invitations and close trades whose players walked apart, died, left or sat too long.
    fn trim_trades(&mut self, tick: u64) {
        self.invites.retain(|v| tick < v.at + INVITE_TICKS);
        let mut ti = self.trades.len();
        while ti > 0 {
            ti -= 1;
            let (a, b, opened) = {
                let t = &self.trades[ti];
                (t.a, t.b, t.opened)
            };
            let gone = self.pi_of(a).is_none() || self.pi_of(b).is_none();
            let dead = !self.pi_of(a).map_or(false, |pi| self.trade_ready(pi))
                || !self.pi_of(b).map_or(false, |pi| self.trade_ready(pi));
            let far = match (self.pi_of(a), self.pi_of(b)) {
                (Some(pa), Some(pb)) => {
                    let (pa, pb) = (&self.players[pa], &self.players[pb]);
                    dist(pa.x, pa.y, pb.x, pb.y) > TRADE_LEAVE_RANGE
                }
                _ => true,
            };
            let stale = tick > opened + TRADE_TICKS;
            if gone || dead || far || stale {
                self.close_trade(ti, 0, "The trade ended.");
            }
        }
    }

    fn send_shop(&mut self, pi: usize, npc: u16) {
        let entries: Vec<protocol::ShopItem> = content::shop::stock(npc)
            .into_iter()
            .filter_map(|e| Self::item_info(e.item, 0, 1).map(|info| protocol::ShopItem { info, price: e.price }))
            .collect();
        let chunks: Vec<&[protocol::ShopItem]> = entries.chunks(3).collect();
        let n = chunks.len();
        for (c, part) in chunks.into_iter().enumerate() {
            self.push(
                pi,
                ServerMsg::Shop {
                    npc,
                    chunk: c as u8,
                    last: c + 1 == n,
                    entries: part.to_vec(),
                    pande: content::shop::is_pande(npc),
                },
            );
        }
        self.send_wallet(pi);
    }

    /// The trader `npc` if it is in this zone, a trader and within reach of the player.
    fn trader_near(&mut self, pi: usize, npc: u16) -> Option<&'static story::NpcDef> {
        self.npc_near(pi, npc, |id| content::shop::is_trader(id) || content::shop::is_pande(id))
    }

    fn npc_near(&mut self, pi: usize, npc: u16, ok: fn(u16) -> bool) -> Option<&'static story::NpcDef> {
        let n = story::npc(npc).filter(|n| self.zone.npcs.contains(&n.id) && ok(n.id))?;
        let p = &self.players[pi];
        if dist(p.x, p.y, n.x, n.y) > INTERACT_RANGE + 1.0 {
            self.notice(pi, 4, format!("{} is too far away.", n.name));
            return None;
        }
        Some(n)
    }

    fn buy(&mut self, pi: usize, npc: u16, item: u32, count: u32) {
        let Some(n) = self.trader_near(pi, npc) else { return };
        let Some(price) = content::shop::price_of(npc, item) else {
            self.notice(pi, 4, format!("{} does not sell that.", n.name));
            return;
        };
        let Some(def) = story::item(item) else { return };
        let count = count.clamp(1, story::STACK_MAX);
        let total = price as u64 * count as u64;
        if item > story::BAG_ITEM_BASE && item <= story::BAG_ITEM_BASE + 4 {
            let which = (item - story::BAG_ITEM_BASE) as u8 + 1; // bag number 2..=5
            if self.players[pi].bags + 1 != which {
                let msg = if which <= self.players[pi].bags { "You already have that bag." } else { "Buy the bags in order." };
                self.notice(pi, 4, msg.to_string());
                return;
            }
            if !self.burn_kepeng(pi, price as u64, "bag") {
                self.notice(pi, 4, "Not enough kepeng.".to_string());
                return;
            }
            self.players[pi].bags = which;
            self.notice(pi, 0, format!("Bag {which} is yours."));
            self.send_bags(pi);
            return;
        }
        if story::stack_max(def) == 1 && count > 1 && !self.can_fit(pi, item, count) {
            self.notice(pi, 4, "Your bags are too full.".to_string());
            return;
        }
        if !self.can_fit(pi, item, count) {
            self.notice(pi, 4, "Your bags are too full.".to_string());
            return;
        }
        if !self.burn_kepeng(pi, total, "shop") {
            self.notice(pi, 4, "Not enough kepeng.".to_string());
            return;
        }
        self.add_item_why(pi, item, count, "shop buy");
    }

    fn sell(&mut self, pi: usize, npc: u16, slot: usize, count: u32) {
        let Some(_n) = self.trader_near(pi, npc) else { return };
        let Some(st) = self.players[pi].items.get(slot).copied() else { return };
        let (id, have) = (st.id, st.count);
        let Some(def) = story::item(id) else { return };
        let price = story::sell_price(def);
        if price == 0 {
            self.notice(pi, 4, format!("Nobody buys {}.", def.name));
            return;
        }
        let count = count.clamp(1, have);
        // A worn piece stays on until it is taken off. Identity, not definition: another copy of the same sword
        // in the bag is still sellable.
        if self.players[pi].equip_uid.contains(&st.uid) {
            self.notice(pi, 4, format!("Take {} off first.", def.name));
            return;
        }
        let p = &mut self.players[pi];
        if have <= count {
            p.items.remove(slot);
        } else {
            p.items[slot].count = have - count;
        }
        let total = price as u64 * count as u64;
        self.mint_kepeng(pi, total, "sale");
        self.notice(pi, 0, format!("Sold {} x{} for {} kepeng.", def.name, count, total));
        self.send_inventory(pi);
        self.send_grades(pi);
    }

    /// Wire entry point: sell from the bag entry named by `uid`.
    fn sell_uid(&mut self, pi: usize, npc: u16, uid: u32, count: u32) {
        let Some(idx) = self.players[pi].uid_index(uid) else { return };
        self.sell(pi, npc, idx, count);
    }

    /// Progress toward the next job step: (title now, title next, rows with have and need, all trials met).
    fn job_status(&self, pi: usize) -> (String, String, Vec<protocol::JobRow>, bool) {
        let p = &self.players[pi];
        let now = content::job::title(p.class, p.job_tier, p.job_branch);
        let Some(step) = content::job::step(p.job_tier + 1) else {
            return (now, String::new(), Vec::new(), false);
        };
        let branch = if p.job_tier == 1 { content::job::best_branch(p.class, &p.mastery) } else { p.job_branch };
        let next = content::job::title(p.class, step.tier, branch);
        // The Trial of the Craft counts only the shared base-job skills, never the specialist kit.
        let skills: Vec<&content::SkillDef> = content::SKILLS
            .iter()
            .filter(|s| s.class == 0 && s.job == content::base_job(p.class) && s.kind != Kind::Todo)
            .collect();
        let need_skills = step.skills_at_rank.min(skills.len()) as u32;
        let ranked = skills.iter().filter(|s| content::rank_for(p.skill_uses[content::slot(s.id).min(15)]) >= step.rank).count() as u32;
        let mastery = gear::mastery_level(p.mastery[branch as usize]);
        let rows = vec![
            protocol::JobRow { label: "Level".into(), have: p.level.min(step.level), need: step.level },
            protocol::JobRow { label: format!("Trial of the Hand: {} mastery", content::job::style_label(branch)), have: mastery.min(step.mastery), need: step.mastery },
            protocol::JobRow { label: format!("Trial of the Craft: skills at rank {}", step.rank), have: ranked.min(need_skills), need: need_skills },
            protocol::JobRow { label: "Trial of the Road: kills near your level".into(), have: p.road_kills.min(step.kills), need: step.kills },
        ];
        let ok = rows.iter().all(|r| r.have >= r.need);
        (now, next, rows, ok)
    }

    fn send_job(&mut self, pi: usize, npc: u16) {
        let (title, next_title, rows, can_advance) = self.job_status(pi);
        let tier = self.players[pi].job_tier;
        self.push(pi, ServerMsg::Job { npc, tier, title, next_title, rows, can_advance });
    }

    fn advance_job(&mut self, pi: usize, npc: u16) {
        let Some(_n) = self.npc_near(pi, npc, content::shop::is_job_master) else { return };
        let (_, _, _, ok) = self.job_status(pi);
        if !ok {
            self.notice(pi, 4, "The trials are not finished yet.".to_string());
            self.send_job(pi, npc);
            return;
        }
        let p = &mut self.players[pi];
        let tier = p.job_tier + 1;
        if tier == 2 {
            p.job_branch = content::job::best_branch(p.class, &p.mastery);
        }
        p.job_tier = tier;
        p.road_kills = 0;
        let branch = p.job_branch;
        // the weapon in hand must match the style: anything else goes back to the bag
        let wslot = gear::SLOT_WEAPON as usize;
        let mut note = String::new();
        if p.equipment[wslot] != 0 {
            let wt = story::item(p.equipment[wslot]).map(|d| d.wtype).unwrap_or(gear::WT_NONE);
            if wt != gear::WT_NONE && wt != branch {
                p.equipment[wslot] = 0;
                p.equip_uid[wslot] = 0;
                p.equip_grades[wslot] = 0;
                if branch != gear::WT_KNIFE {
                    let s = gear::SLOT_SHIELD as usize;
                    p.equipment[s] = 0;
                    p.equip_uid[s] = 0;
                    p.equip_grades[s] = 0;
                }
                note = " Your old weapon was put back in the bag.".to_string();
            }
        }
        p.refresh_look();
        let title = content::job::title(p.class, tier, branch);
        let trial = story::trial_for(p.class, tier - 1).and_then(|t| story::npc(t.giver));
        self.notice(pi, 3, format!("Level Up Job! You are now {title}.{note}"));
        if let Some(g) = trial {
            self.notice(pi, 0, format!("A trial awaits: seek {}, {}.", g.name, g.title));
        }
        self.send_equipment(pi);
        self.send_job(pi, npc);
    }

    fn send_bags(&mut self, pi: usize) {
        let owned = self.players[pi].bags;
        self.push(pi, ServerMsg::Bags { owned });
    }

    /// Wear an owned item. `auto` equips only into an empty slot (loot and rewards); a player's own request may swap.
    /// Legacy entry point: equip the first bag copy of a definition that no slot wears. Kept for auto-equip and
    /// tests; the wire uses `equip_uid`.
    fn equip(&mut self, pi: usize, item: u32, auto: bool) {
        let p = &self.players[pi];
        let Some(idx) = p.items.iter().position(|s| s.id == item && !p.equip_uid.contains(&s.uid)) else {
            return;
        };
        self.equip_at(pi, idx, auto);
    }

    /// Wire entry point: equip exactly the bag entry named by `uid`. Resolves identity once, then the index is
    /// reused for the whole attempt (nothing mutates the bag before it is applied).
    fn equip_uid(&mut self, pi: usize, uid: u32, auto: bool) {
        let Some(idx) = self.players[pi].uid_index(uid) else { return };
        self.equip_at(pi, idx, auto);
    }

    fn equip_at(&mut self, pi: usize, idx: usize, auto: bool) {
        let p = &self.players[pi];
        let Some(st) = p.items.get(idx) else { return };
        let (item, item_grade, item_uid) = (st.id, st.grade, st.uid);
        let Some(def) = story::item(item) else { return };
        if def.slot == gear::SLOT_NONE || p.worn_slot(item_uid).is_some() {
            return;
        }
        if def.classes & gear::class_bit(p.class) == 0 {
            if !auto {
                self.notice(pi, 4, format!("{} cannot be used by your class.", def.name));
            }
            return;
        }
        if def.level > p.level {
            if !auto {
                self.notice(pi, 4, format!("{} needs level {}.", def.name, def.level));
            }
            return;
        }
        if def.wtype != gear::WT_NONE && p.job_tier >= 2 && def.wtype != p.job_branch {
            if !auto {
                let n = format!("Your path is {}: you can only wield that kind of weapon.", content::job::style_label(p.job_branch));
                self.notice(pi, 4, n);
            }
            return;
        }
        if def.wtype != gear::WT_NONE {
            let need = gear::mastery_required(def.level);
            let have = gear::mastery_level(p.mastery[def.wtype as usize]);
            if have < need {
                if !auto {
                    let n = format!("{} needs {} mastery {} (yours: {}). Fight with that weapon type to train it.", def.name, gear::WT_NAMES[def.wtype as usize].to_lowercase(), need, have);
                    self.notice(pi, 4, n);
                }
                return;
            }
        }
        if def.slot == gear::SLOT_SHIELD && p.weapon_type() != gear::WT_KNIFE {
            if !auto {
                self.notice(
                    pi,
                    4,
                    "A shield can only be carried with a knife.".to_string(),
                );
            }
            return;
        }
        let Some(slot) = gear::target_slot(def.slot, &p.equipment) else {
            return;
        };
        if auto && p.equipment[slot] != 0 {
            return;
        }
        let p = &mut self.players[pi];
        let had_grades = p.has_worn_grade();
        let mut dropped_shield = false;
        if gear::two_handed(def.wtype) && p.equipment[gear::SLOT_SHIELD as usize] != 0 {
            let shield_uid = p.equip_uid[gear::SLOT_SHIELD as usize];
            let shield_grade = p.equip_grades[gear::SLOT_SHIELD as usize];
            if shield_grade != 0 {
                if let Some(i) = p.uid_index(shield_uid) {
                    p.items[i].grade = shield_grade;
                }
            }
            p.equipment[gear::SLOT_SHIELD as usize] = 0; // two hands on the weapon: the shield goes back to the pack
            p.equip_uid[gear::SLOT_SHIELD as usize] = 0;
            p.equip_grades[gear::SLOT_SHIELD as usize] = 0;
            dropped_shield = true;
        }
        // The outgoing piece keeps its note in its own bag entry before the worn slot forgets it.
        let old_uid = p.equip_uid[slot];
        let old_grade = p.equip_grades[slot];
        if old_uid != 0 && old_grade != 0 {
            if let Some(i) = p.uid_index(old_uid) {
                p.items[i].grade = old_grade;
            }
        }
        p.equipment[slot] = item;
        // The grade belongs to the instance being worn, not to whichever copy comes first by definition.
        p.equip_uid[slot] = item_uid;
        p.equip_grades[slot] = item_grade;
        p.refresh_look();
        let cap = p.max_hp();
        p.hp = p.hp.min(cap);
        self.notice(pi, 0, format!("Equipped: {}", def.name));
        if dropped_shield {
            self.notice(
                pi,
                0,
                "Both hands are on the weapon: the shield was put away.".to_string(),
            );
        }
        self.send_equipment(pi);
        if had_grades || self.players[pi].has_worn_grade() {
            self.announce_grades(pi); // observers hear about sheen going on or off
        }
    }

    /// Swap two bag stacks. Cosmetic order only: ownership, counts and grades travel with their stacks.
    fn move_item(&mut self, pi: usize, a: usize, b: usize) {
        let len = self.players[pi].items.len();
        if a == b || a >= len || b >= len {
            return;
        }
        self.players[pi].items.swap(a, b);
        self.send_inventory(pi);
        self.send_grades(pi);
    }

    fn unequip(&mut self, pi: usize, slot: u8) {
        let s = slot as usize;
        if s >= EQUIP_SLOTS || self.players[pi].equipment[s] == 0 {
            return;
        }
        let name = story::item(self.players[pi].equipment[s])
            .map(|d| d.name)
            .unwrap_or("item");
        let had_grades = self.players[pi].has_worn_grade();
        let p = &mut self.players[pi];
        let worn_uid = p.equip_uid[s];
        let grade = p.equip_grades[s];
        if grade != 0 {
            if let Some(i) = p.uid_index(worn_uid) {
                p.items[i].grade = grade;
            }
        }
        p.equipment[s] = 0;
        p.equip_uid[s] = 0;
        p.equip_grades[s] = 0;
        if s == gear::SLOT_WEAPON as usize {
            let shield_uid = p.equip_uid[gear::SLOT_SHIELD as usize];
            let shield_grade = p.equip_grades[gear::SLOT_SHIELD as usize];
            if shield_grade != 0 {
                if let Some(i) = p.uid_index(shield_uid) {
                    p.items[i].grade = shield_grade;
                }
            }
            p.equipment[gear::SLOT_SHIELD as usize] = 0; // no knife, no shield
            p.equip_uid[gear::SLOT_SHIELD as usize] = 0;
            p.equip_grades[gear::SLOT_SHIELD as usize] = 0;
        }
        p.refresh_look();
        let cap = p.max_hp();
        p.hp = p.hp.min(cap);
        self.notice(pi, 0, format!("Removed: {name}"));
        self.send_equipment(pi);
        if had_grades {
            self.announce_grades(pi);
        }
    }

    // ------------------------------------------------------------------ Penjaga spirit slot

    fn spirit_state_msg(&self, pi: usize) -> ServerMsg {
        let p = &self.players[pi];
        match p.spirit {
            Some(s) => {
                let left = s.ready.saturating_sub(self.tick);
                ServerMsg::SpiritState {
                    vessel: s.vessel,
                    bond: s.bond,
                    strain: s.strain,
                    bound: s.bound,
                    rank: spirit::rank(s.bond),
                    ready_secs: left.div_ceil(TICK_HZ).min(255) as u8,
                }
            }
            None => ServerMsg::SpiritState {
                vessel: 0,
                bond: 0,
                strain: 0,
                bound: false,
                rank: 0,
                ready_secs: 0,
            },
        }
    }

    fn send_spirit(&mut self, pi: usize) {
        let msg = self.spirit_state_msg(pi);
        self.push(pi, msg);
    }

    fn send_spirit_rules(&mut self, pi: usize) {
        let site = spirit::vessel_for(self.players[pi].race)
            .and_then(spirit::site_for)
            .unwrap_or(0);
        self.push(
            pi,
            ServerMsg::SpiritRules {
                site,
                bind_grains: spirit::BIND_GRAINS as u8,
                rebind_grains: spirit::REBIND_GRAINS as u8,
                rite_grains: spirit::RITE_GRAINS as u8,
                day_cap: spirit::DAY_CAP as u8,
                week_bond: spirit::WEEK_BOND,
                absorb: [spirit::absorb(1) as u8, spirit::absorb(3) as u8, spirit::absorb(5) as u8],
                every: [spirit::every(1), spirit::every(3), spirit::every(5)],
                brand_pct: [spirit::brand_pct(1) as u8, spirit::brand_pct(3) as u8, spirit::brand_pct(5) as u8],
            },
        );
    }

    fn spirit_grain(&self, pi: usize) -> u32 {
        self.players[pi]
            .items
            .iter()
            .filter(|s| s.id == story::MUSTIKA_GRAIN)
            .map(|s| s.count)
            .sum()
    }

    /// Burns `need` grains in place. The caller has already checked the count.
    fn burn_spirit_grain(&mut self, pi: usize, need: u32, why: &str) {
        let left = {
            let p = &mut self.players[pi];
            let mut left = need;
            for s in p.items.iter_mut().rev() {
                if left == 0 {
                    break;
                }
                if s.id != story::MUSTIKA_GRAIN || s.count == 0 {
                    continue;
                }
                let take = s.count.min(left);
                s.count -= take;
                left -= take;
            }
            p.items.retain(|s| s.count > 0);
            left
        };
        debug_assert_eq!(left, 0, "the grain was counted before it was burned");
        if need > 0 {
            let id = self.players[pi].id;
            self.ledger.debit(id, Currency::Grain, need as u64, why);
            self.send_inventory(pi);
        }
    }

    fn refuse_spirit(&mut self, pi: usize, action: u8, text: impl Into<String>) {
        let (vessel, bond) = self
            .players[pi]
            .spirit
            .map(|s| (s.vessel, s.bond))
            .unwrap_or((0, 0));
        let text = text.into();
        self.push(
            pi,
            ServerMsg::SpiritResult {
                action,
                result: 2,
                vessel,
                bond,
                text: text.clone(),
            },
        );
        self.notice(pi, 4, text);
        self.send_spirit(pi);
    }

    /// Bind (0), release (1) or the weekly rite (2). Every refusal spends nothing and never touches the stone.
    fn spirit_action(&mut self, pi: usize, site: u16, action: u8) {
        if !self.players[pi].alive() {
            return;
        }
        if self.players[pi].channel.is_some() {
            self.refuse_spirit(pi, action, "Not while you are channelling. Let the thread go first.");
            return;
        }
        let tick = self.tick;
        let p = &self.players[pi];
        if p.last_hurt != 0 && tick < p.last_hurt + spirit::ACT_OUT_OF_COMBAT_TICKS {
            self.refuse_spirit(pi, action, "Catch your breath first. The stone hears only a calm hand.");
            return;
        }
        let Some(vessel) = spirit::vessel_for(p.race) else { return };
        let expected = spirit::site_for(vessel).unwrap_or(0);
        if site != expected {
            self.refuse_spirit(pi, action, "This is not the place where this stone listens.");
            return;
        }
        let Some(node) = story::NODES.iter().find(|n| n.id == site && self.zone.nodes.contains(&n.id)) else {
            self.refuse_spirit(pi, action, "This stone's listening site is in another reach.");
            return;
        };
        let p = &self.players[pi];
        if dist(p.x, p.y, node.x, node.y) > NODE_RANGE {
            self.refuse_spirit(pi, action, format!("Step closer to the {}.", node.name));
            return;
        }
        let name = story::item(vessel).map(|d| d.name).unwrap_or("mustika");
        match action {
            0 => {
                let has_stone = self.players[pi].items.iter().any(|s| s.id == vessel);
                if !has_stone {
                    self.refuse_spirit(pi, action, format!("The {name} is not in your bag."));
                    return;
                }
                let existing = self.players[pi].spirit;
                if existing.is_some_and(|s| s.bound) {
                    self.refuse_spirit(pi, action, format!("{name} is already bound. Release it first."));
                    return;
                }
                let need = if existing.is_some() { spirit::REBIND_GRAINS } else { spirit::BIND_GRAINS };
                let have = self.spirit_grain(pi);
                if have < need {
                    self.refuse_spirit(pi, action, format!("The binding needs {need} Mustika Grain (you hold {have})."));
                    return;
                }
                self.burn_spirit_grain(pi, need, "spirit binding");
                let slot = existing.unwrap_or(SpiritSlot {
                    vessel,
                    bond: 1,
                    strain: 0,
                    bound: false,
                    counter: 0,
                    ready: 0,
                    rest_at: 0,
                });
                self.players[pi].spirit = Some(SpiritSlot { bound: true, ..slot });
                self.vein_stir += 1;
                let bond = self.players[pi].spirit.map(|s| s.bond).unwrap_or(1);
                let text = if existing.is_some() {
                    format!("The stone wakes. {name} returns: ikatan {bond}/100.")
                } else {
                    format!("{name} settles into the stone. Ikatan 1/100.")
                };
                self.push(pi, ServerMsg::SpiritResult { action, result: 1, vessel, bond, text: text.clone() });
                self.notice(pi, 0, text);
                self.send_spirit(pi);
                self.announce_spirit(pi);
            }
            1 => {
                let Some(s) = self.players[pi].spirit else {
                    self.refuse_spirit(pi, action, "No spirit is bound.");
                    return;
                };
                if !s.bound {
                    self.refuse_spirit(pi, action, format!("{name} is already sleeping."));
                    return;
                }
                self.players[pi].spirit = Some(SpiritSlot { bound: false, ..s });
                self.vein_stir += 1;
                let text = format!("You open your hand. {name} sleeps in the stone; ikatan {} is kept.", s.bond);
                self.push(pi, ServerMsg::SpiritResult { action, result: 1, vessel, bond: s.bond, text: text.clone() });
                self.notice(pi, 0, text);
                self.send_spirit(pi);
                self.announce_spirit(pi); // clears the aura for everyone nearby
            }
            2 => {
                let Some(s) = self.players[pi].spirit else {
                    self.refuse_spirit(pi, action, "No spirit is bound.");
                    return;
                };
                if !s.bound {
                    self.refuse_spirit(pi, action, format!("{name} is sleeping. Bind it before the rite."));
                    return;
                }
                if s.bond >= spirit::BOND_MAX {
                    self.refuse_spirit(pi, action, format!("{name} is already fully bound."));
                    return;
                }
                let week = day_number() / 7;
                if self.players[pi].spirit_week == week {
                    self.refuse_spirit(pi, action, "The rite has already been said this week.");
                    return;
                }
                let need = spirit::RITE_GRAINS;
                let have = self.spirit_grain(pi);
                if have < need {
                    self.refuse_spirit(pi, action, format!("The rite needs {need} Mustika Grain (you hold {have})."));
                    return;
                }
                self.burn_spirit_grain(pi, need, "spirit rite");
                let bond = (s.bond + spirit::WEEK_BOND).min(spirit::BOND_MAX);
                self.players[pi].spirit = Some(SpiritSlot { bond, strain: 0, rest_at: 0, ..s });
                self.players[pi].spirit_week = week;
                self.vein_stir += 1;
                let text = format!("The rite is heard. {name} rests easy: ikatan {bond}/100.");
                self.push(pi, ServerMsg::SpiritResult { action, result: 1, vessel, bond, text: text.clone() });
                self.notice(pi, 0, text);
                self.send_spirit(pi);
                self.announce_spirit(pi);
            }
            _ => {}
        }
    }

    /// Bond from a qualifying kill, capped per account per day. Only the rank-up is announced.
    fn spirit_on_kill(&mut self, pi: usize, mob_level: u32) {
        if self.players[pi].level > mob_level + 5 {
            return; // trivial kills do not deepen a bond
        }
        let day = day_number();
        let (before, gained) = {
            let p = &mut self.players[pi];
            let entry = &mut p.spirit_day;
            if entry.0 != day {
                *entry = (day, 0);
            }
            if entry.1 >= spirit::DAY_CAP {
                return;
            }
            let Some(mut s) = p.spirit else { return };
            if !s.bound || s.strain >= spirit::STRAIN_MAX || s.bond >= spirit::BOND_MAX {
                return;
            }
            let before = s.bond;
            let room = (spirit::BOND_MAX - s.bond).min(spirit::KILL_BOND).min((spirit::DAY_CAP - entry.1) as u8);
            if room == 0 {
                return;
            }
            entry.1 += room as u16;
            s.bond += room;
            p.spirit = Some(s);
            (before, s.bond)
        };
        let vessel = self.players[pi].spirit.map(|s| s.vessel).unwrap_or(0);
        let name = story::item(vessel).map(|d| d.name).unwrap_or("spirit");
        if gained == spirit::BOND_MAX {
            self.notice(pi, 3, format!("{name} is fully awake. Ikatan 100/100."));
        } else if before < 50 && gained >= 50 {
            self.notice(pi, 3, format!("{name} stirs. Ikatan reaches {gained}/100."));
        }
        if spirit::rank(before) != spirit::rank(gained) {
            self.announce_spirit(pi);
        }
        self.send_spirit(pi);
    }

    fn spirit_on_death(&mut self, pi: usize) {
        let tick = self.tick;
        let Some(s) = self.players[pi].spirit else { return };
        if !s.bound {
            return;
        }
        let bond = s.bond.saturating_sub(spirit::DEATH_BOND_LOSS);
        let strain = (s.strain + 1).min(spirit::STRAIN_MAX);
        self.players[pi].spirit = Some(SpiritSlot {
            bond,
            strain,
            rest_at: tick + spirit::REST_TICKS,
            ..s
        });
        let name = story::item(s.vessel).map(|d| d.name).unwrap_or("spirit");
        self.notice(pi, 4, format!("{name} flinches. Ikatan falls to {bond}/100, gelisah {strain}/5."));
        if spirit::rank(s.bond) != spirit::rank(bond) {
            self.announce_spirit(pi);
        }
        self.send_spirit(pi);
    }

    /// One strain clears per minute out of combat. Called once per tick per player.
    fn spirit_rest(&mut self, pi: usize) {
        let tick = self.tick;
        let Some(s) = self.players[pi].spirit else { return };
        if s.strain == 0 || !s.bound || tick < s.rest_at {
            return;
        }
        if self.players[pi].last_hurt != 0 && tick < self.players[pi].last_hurt + spirit::ACT_OUT_OF_COMBAT_TICKS {
            return;
        }
        let strain = s.strain - 1;
        self.players[pi].spirit = Some(SpiritSlot {
            strain,
            rest_at: if strain == 0 { 0 } else { tick + spirit::REST_TICKS },
            ..s
        });
        self.send_spirit(pi);
    }

    /// Dwadasa intercedes when a blow would take an Atlantean below 30% max HP. Returns the damage after the ward.
    fn spirit_ward(&mut self, pi: usize, dmg: u32) -> u32 {
        let tick = self.tick;
        let p = &self.players[pi];
        if p.race != Race::Atlantean {
            return dmg;
        }
        let Some(s) = p.spirit else { return dmg };
        if !s.bound || s.bond == 0 || s.strain >= spirit::STRAIN_MAX || tick < s.ready {
            return dmg;
        }
        let max_hp = p.max_hp();
        let threshold = max_hp * 30 / 100;
        if p.hp <= threshold || dmg < p.hp.saturating_sub(threshold) {
            return dmg;
        }
        let rank = spirit::rank(s.bond);
        let absorbed = (dmg * spirit::absorb(rank) / 100).min(dmg);
        let ready = tick + spirit::ward_secs(rank) * TICK_HZ;
        self.players[pi].spirit = Some(SpiritSlot { ready, ..s });
        self.notice(pi, 0, "Dwadasa steps between you and the blow.");
        self.send_spirit(pi);
        dmg - absorbed
    }

    /// Bara brands every few direct hits. Called by player-attack paths only, never by burn ticks, turrets or zones.
    fn spirit_brand(&mut self, pi: usize, mi: usize, dmg: u32) {
        let tick = self.tick;
        let Some(s) = self.players[pi].spirit else { return };
        if !s.bound || s.bond == 0 || s.strain >= spirit::STRAIN_MAX {
            return;
        }
        let rank = spirit::rank(s.bond);
        let need = spirit::every(rank);
        let counter = s.counter + 1;
        if counter < need {
            self.players[pi].spirit = Some(SpiritSlot { counter, ..s });
            return;
        }
        self.players[pi].spirit = Some(SpiritSlot { counter: 0, ..s });
        let owner = self.players[pi].id;
        let burn = (dmg * spirit::brand_pct(rank) / 100).max(1);
        if let Some(m) = self.mobs.get_mut(mi) {
            if m.hp > 0 {
                m.burn = Some(Burn {
                    owner,
                    until: tick + 3 * TICK_HZ,
                    next: tick + TICK_HZ,
                    dmg: burn,
                });
            }
        }
    }

    fn hit_mob_direct(&mut self, pi: usize, mi: usize, dmg: u32) {
        self.spirit_brand(pi, mi, dmg);
        self.hit_mob(pi, mi, dmg);
    }

    // ------------------------------------------------------------------ attunement (Pande Mustika)

    /// Teach the piece at `place`/`index` one more note. All-or-nothing: every refusal spends nothing, and only
    /// after the grain and the fee are burned does the server roll. The client never sends an outcome.
    fn attune(&mut self, pi: usize, npc: u16, place: u8, index: u8) {
        if self.npc_near(pi, npc, content::shop::is_pande).is_none() || !self.players[pi].alive() {
            return;
        }
        if self.players[pi].channel.is_some() {
            self.refuse_attune(pi, 0, 0, "Not while you are channelling. Let the thread go first.");
            return;
        }
        if self.tick < self.players[pi].attune_ready {
            // one attempt per two seconds; say so instead of dropping the click, or a player double-clicks into a second spend
            self.refuse_attune(pi, 0, 0, "The Pande is still listening to the last note. Give it a moment.");
            return;
        }
        let p = &self.players[pi];
        let (item, grade) = match place {
            0 => {
                let s = index as usize;
                if s >= EQUIP_SLOTS {
                    return;
                }
                (p.equipment[s], p.equip_grades[s])
            }
            1 => match p.items.get(index as usize) {
                Some(st) => (st.id, st.grade),
                None => return,
            },
            _ => return,
        };
        let Some(def) = story::item(item) else { return };
        let Some(next) = attune::next_grade(grade) else {
            self.refuse_attune(pi, item, grade, "Already +7: this piece has learned every note it can hold.");
            return;
        };
        if def.slot == gear::SLOT_NONE || def.quest_item || def.use_hp + def.use_fp + def.use_energy > 0 {
            self.refuse_attune(pi, item, grade, format!("{} is not a piece to attune.", def.name));
            return;
        }
        let tier = gear::family_tier(def.family).min(9) as u8;
        let grain_need = attune::grains(next, tier);
        let fee = attune::fee(next, tier) as u64;
        let grain_have: u32 = self.players[pi]
            .items
            .iter()
            .filter(|s| s.id == story::MUSTIKA_GRAIN)
            .map(|s| s.count)
            .sum();
        if grain_have < grain_need {
            self.refuse_attune(pi, item, grade, format!("{} needs {grain_need} Mustika Grain (you hold {grain_have}).", def.name));
            return;
        }
        if self.players[pi].kepeng < fee {
            self.refuse_attune(pi, item, grade, format!("The lesson costs {fee} kepeng."));
            return;
        }
        // Burn the lesson and the fee. From here the attempt always resolves; only the grade is uncertain.
        self.burn_kepeng(pi, fee, "attune");
        // Burn the grain in place: emptying a stack must not shift the bag, or the grade would land on a
        // different piece than the one that paid (the index was chosen before this). Empty stacks are
        // dropped once the grade is written.
        let left = {
            let p = &mut self.players[pi];
            let mut left = grain_need;
            for s in p.items.iter_mut().rev() {
                if left == 0 {
                    break;
                }
                if s.id != story::MUSTIKA_GRAIN || s.count == 0 {
                    continue;
                }
                let take = s.count.min(left);
                s.count -= take;
                left -= take;
            }
            left
        };
        debug_assert_eq!(left, 0, "the grain was counted before it was burned");
        if grain_need > 0 {
            let id = self.players[pi].id;
            self.ledger.debit(id, Currency::Grain, grain_need as u64, "attunement");
        }
        self.vein_stir += grain_need as u64;
        self.players[pi].attune_ready = self.tick + ATTUNE_COOLDOWN_TICKS;
        let held = self.roll() < attune::chance(next) as u32;
        let final_grade = if held {
            next
        } else if next == attune::MAX {
            attune::after_failure(next)
        } else {
            grade
        };
        {
            let p = &mut self.players[pi];
            match place {
                0 => {
                    p.equip_grades[index as usize] = final_grade;
                    // worn gear also sits in the bag: keep its own bag copy in step so taking it off cannot forget
                    // the note (by uid: a duplicate of this definition may sit unattuned in another slot)
                    if let Some(i) = p.uid_index(p.equip_uid[index as usize]) {
                        p.items[i].grade = final_grade;
                    }
                }
                _ => {
                    if let Some(st) = p.items.get_mut(index as usize) {
                        st.grade = final_grade;
                    }
                }
            }
            p.items.retain(|s| s.count > 0);
        }
        let (result, text) = if held {
            (1u8, format!("The note holds. {} is now +{final_grade}.", def.name))
        } else if final_grade < grade {
            (3u8, format!("The piece forgets itself: {} falls to +{final_grade}.", def.name))
        } else {
            (2u8, format!("The grain burns out. The note slips: {} stays +{grade}.", def.name))
        };
        self.push(pi, ServerMsg::AttuneResult { item, grade: final_grade, result, text: text.clone() });
        self.notice(pi, if held { 0 } else { 4 }, text);
        self.send_inventory(pi);
        self.send_grades(pi);
        if place == 0 {
            let cap = self.players[pi].max_hp();
            self.players[pi].hp = self.players[pi].hp.min(cap);
            if grade > 0 || final_grade > 0 {
                self.announce_grades(pi);
            }
        }
    }

    /// Wire entry point: attune the piece named by `uid`, worn or in the bag. The uid alone finds it, so a
    /// duplicate of the same definition can never be mistaken for it.
    fn attune_uid(&mut self, pi: usize, npc: u16, uid: u32) {
        let p = &self.players[pi];
        let spot = match p.worn_slot(uid) {
            Some(slot) => Some((0u8, slot as u8)),
            None => p.uid_index(uid).filter(|&i| i <= u8::MAX as usize).map(|i| (1u8, i as u8)),
        };
        if let Some((place, index)) = spot {
            self.attune(pi, npc, place, index);
        }
    }

    fn refuse_attune(&mut self, pi: usize, item: u32, grade: u8, text: impl Into<String>) {
        self.push(pi, ServerMsg::AttuneResult { item, grade, result: 4, text: text.into() });
    }

    fn send_attune_rules(&mut self, pi: usize) {
        self.push(
            pi,
            ServerMsg::AttuneRules {
                chances: attune::CHANCES,
                grains: attune::GRAINS,
                fees: attune::FEES,
                pct: attune::PCT,
            },
        );
    }

    /// Every grade this character holds: the eleven worn slots then one per bag slot.
    fn send_grades(&mut self, pi: usize) {
        let (equip, bag) = {
            let p = &self.players[pi];
            (p.equip_grades.to_vec(), p.items.iter().map(|s| s.grade).collect())
        };
        self.push(pi, ServerMsg::Grades { equip, bag });
    }

    fn send_player_grades(&mut self, observer: usize, target: usize) {
        let grades = self.players[target].look_grades();
        let id = self.players[target].id;
        self.push(observer, ServerMsg::PlayerGrades { id, grades });
    }

    /// Tells the players whose view covers `pi` that its worn sheen changed. Only attuned characters cost anything.
    fn announce_grades(&mut self, pi: usize) {
        let (cx, cy) = cell_of(self.players[pi].x, self.players[pi].y);
        let grades = self.players[pi].look_grades();
        let id = self.players[pi].id;
        let mut targets = Vec::new();
        for gy in cy.saturating_sub(1)..=(cy + 1).min(GRID_N - 1) {
            for gx in cx.saturating_sub(1)..=(cx + 1).min(GRID_N - 1) {
                for &o in &self.player_grid[gy * GRID_N + gx] {
                    if o as usize != pi {
                        targets.push(self.players[o as usize].addr);
                    }
                }
            }
        }
        for a in targets {
            self.outbox.push((a, ServerMsg::PlayerGrades { id, grades }));
        }
    }

    /// The companion message for one player: the people's vessel and rank while the spirit is bound and awake.
    fn spirit_aura_msg(&self, pi: usize) -> ServerMsg {
        let p = &self.players[pi];
        let (vessel, rank) = p
            .spirit
            .filter(|s| s.bound && s.bond > 0)
            .map(|s| (s.vessel, spirit::rank(s.bond)))
            .unwrap_or((0, 0));
        ServerMsg::SpiritAura {
            id: p.id,
            vessel,
            rank,
        }
    }

    /// Tells the players whose view covers `pi` (and `pi` itself) that its companion appeared, changed rank or
    /// went away. Only bound spirits cost anything.
    fn announce_spirit(&mut self, pi: usize) {
        let (cx, cy) = cell_of(self.players[pi].x, self.players[pi].y);
        let msg = self.spirit_aura_msg(pi);
        let mut targets = vec![self.players[pi].addr];
        for gy in cy.saturating_sub(1)..=(cy + 1).min(GRID_N - 1) {
            for gx in cx.saturating_sub(1)..=(cx + 1).min(GRID_N - 1) {
                for &o in &self.player_grid[gy * GRID_N + gx] {
                    if o as usize != pi {
                        targets.push(self.players[o as usize].addr);
                    }
                }
            }
        }
        for a in targets {
            self.outbox.push((a, msg.clone()));
        }
    }

    fn send_mastery(&mut self, pi: usize) {
        let points = self.players[pi].mastery.to_vec();
        self.push(pi, ServerMsg::Mastery { points });
    }

    /// Kills train the weapon type in hand: points = mob level, tripled for elites and bosses.
    fn train_weapon(&mut self, pi: usize, def: &MobDef) {
        let wt = self.players[pi].weapon_type();
        if wt == gear::WT_NONE {
            return;
        }
        let gain = def.level.max(1)
            * if def.boss || def.duel || def.xp >= 250 {
                3
            } else {
                1
            };
        let before = gear::mastery_level(self.players[pi].mastery[wt as usize]);
        self.players[pi].mastery[wt as usize] += gain;
        let after = gear::mastery_level(self.players[pi].mastery[wt as usize]);
        self.send_mastery(pi);
        if after > before {
            self.notice(
                pi,
                0,
                format!("{} mastery {}.", gear::WT_NAMES[wt as usize], after),
            );
        }
    }

    /// The worn slots as instance ids (0 = empty). Definitions are looked up through the bag entry, so the client
    /// can always tell which copy of a duplicated definition is worn.
    fn send_equipment(&mut self, pi: usize) {
        let slots = self.players[pi].equip_uid.to_vec();
        self.push(pi, ServerMsg::Equipment { slots });
        self.send_set_bonus(pi);
        self.send_grades(pi);
    }

    /// The kingdom set worn in the most pieces, so the sheet can show what it is paying. Sent with every equipment change.
    fn send_set_bonus(&mut self, pi: usize) {
        let msg = match self.players[pi].best_set() {
            Some((family, pieces)) => {
                let (hp, dmg, def) = gear::set_bonus(pieces);
                ServerMsg::SetBonus {
                    family: gear::FAMILIES[family as usize].name.into(),
                    pieces: pieces as u8,
                    hp_pct: hp,
                    dmg_pct: dmg,
                    def_pct: def,
                }
            }
            None => ServerMsg::SetBonus {
                family: String::new(),
                pieces: 0,
                hp_pct: 0,
                dmg_pct: 0,
                def_pct: 0,
            },
        };
        self.push(pi, msg);
    }

    /// Chance-based gear from kills: elites and bosses always drop a piece of their band, others rarely.
    fn roll_drop(&mut self, pi: usize, def: &MobDef) {
        let sure = def.boss || def.duel || def.xp >= 250;
        // things to sell
        for d in content::loot::junk(def.id) {
            if d.pct >= 100 || self.roll() < d.pct {
                self.add_item(pi, d.item, 1);
            }
        }
        // a potion now and then
        let r = self.roll();
        if let Some(p) = content::loot::potion(def.level, r) {
            self.add_item(pi, p, 1);
        }
        // Vein-touched creatures leave a grain now and then, so the Pande's stock is not the only source.
        let vein_touched = def.id == content::MOB_SLAG_IMP
            || def.id == content::MOB_SLAG_COLOSSUS
            || def.id == content::MOB_LAGOON_SKITTER;
        if vein_touched {
            let pct = if def.boss { 100 } else if sure { 10 } else { 2 };
            if self.roll() < pct {
                let n = if def.boss { 1 + self.roll() % 3 } else { 1 };
                self.add_item_why(pi, story::MUSTIKA_GRAIN, n, "vein-touched drop");
            }
        }
        // a little money
        let (kr, kq) = (self.roll(), self.roll());
        let n = content::loot::kepeng(def.level, kr, sure && !def.boss, def.boss);
        let n = if n > 0 { n + kq % 3 } else { 0 };
        self.mint_kepeng(pi, n as u64, "drop");
        // gear: elites and bosses always, others rarely
        if !sure && self.roll() >= 9 {
            return;
        }
        let race = self.players[pi].race;
        let pick = self.roll() * 100 + self.roll();
        if let Some(id) = gear::drop_for(race, def.level, pick) {
            self.add_item(pi, id, 1);
        }
    }

    fn apply_events(&mut self, pi: usize, events: Vec<Event>) {
        for e in events {
            match e {
                Event::Item { item } => self.add_item(pi, item, 1),
                Event::Reset { quest } => {
                    self.notice(
                        pi,
                        4,
                        "Too slow. The wind-banners go slack. Begin again at the first one.",
                    );
                    if let Some(q) = self.players[pi]
                        .active
                        .iter()
                        .find(|q| q.quest == quest)
                        .copied()
                    {
                        let target = self.step_target(pi, &q);
                        self.push(pi, quest_log(&q, target));
                    }
                }
                Event::Changed { quest, echo } => {
                    if !echo.is_empty() {
                        self.notice(pi, 2, echo);
                    }
                    if let Some(q) = self.players[pi]
                        .active
                        .iter()
                        .find(|q| q.quest == quest)
                        .copied()
                    {
                        let target = self.step_target(pi, &q);
                        self.push(pi, quest_log(&q, target));
                        if q.ready {
                            if let Some(d) = quest::def_of(&q) {
                                let to =
                                    story::npc(d.turn_in).map(|n| n.name).unwrap_or("the giver");
                                self.notice(
                                    pi,
                                    0,
                                    format!("Quest ready: {}. Return to {to}.", d.name),
                                );
                            }
                            self.send_markers(pi);
                        }
                    }
                }
            }
        }
    }

    // ------------------------------------------------------------------ NPCs and quests

    /// Free-form NPC talk. Same range rule as `Interact`, and the answer is only ever text: a model cannot
    /// move the character or touch the world. `talking` is set so a following Accept/TurnIn still knows the NPC.
    fn ask(&mut self, pi: usize, npc_ent: u32, question: &str) {
        if !(NPC_BASE..NODE_BASE).contains(&npc_ent) {
            return;
        }
        let npc_id = (npc_ent - NPC_BASE) as u16;
        let Some(npc) = story::npc(npc_id).filter(|n| self.zone.npcs.contains(&n.id)) else {
            return;
        };
        let text = clean_chat(question);
        if text.is_empty() {
            return;
        }
        let far = {
            let p = &self.players[pi];
            dist(p.x, p.y, npc.x, npc.y) > INTERACT_RANGE
        };
        if far {
            self.notice(pi, 0, format!("{} is too far away.", npc.name));
            return;
        }
        self.players[pi].talking = Some(npc_id);
        let fallback = crate::speech::reply(npc, &text);
        // With a provider configured the answer arrives on a later tick, so the world never waits on the network.
        // A second question while the first is still in flight is answered from the NPC's own lines instead.
        if crate::llm::enabled() {
            let addr = self.players[pi].addr;
            if self.llm_pending.insert(addr) {
                let req = crate::llm::Request {
                    addr,
                    npc: npc_ent,
                    speaker: npc.name.into(),
                    persona: crate::speech::persona(npc),
                    question: text,
                    fallback: fallback.clone(),
                };
                if crate::llm::submit(req) {
                    return;
                }
                self.llm_pending.remove(&addr);
            }
        }
        self.push(
            pi,
            ServerMsg::Speech {
                npc: npc_ent,
                speaker: npc.name.into(),
                text: fallback.text,
                secs: fallback.secs,
                voice: fallback.voice,
            },
        );
    }

    /// A model answer for a player. Called from the server loop when the provider task finishes; the player may
    /// have left or moved to another zone meanwhile, so nothing is sent unless the address is still here.
    pub fn deliver_speech(&mut self, addr: SocketAddr, npc: u32, speaker: String, reply: &crate::speech::Reply) {
        self.llm_pending.remove(&addr);
        let Some(&pi) = self.index.get(&addr) else {
            return;
        };
        if !self.players[pi].alive() {
            return;
        }
        self.push(
            pi,
            ServerMsg::Speech {
                npc,
                speaker,
                text: reply.text.clone(),
                secs: reply.secs,
                voice: reply.voice.clone(),
            },
        );
    }

    fn talk(&mut self, pi: usize, npc_id: u16) {
        let Some(npc) = story::npc(npc_id).filter(|n| self.zone.npcs.contains(&n.id)) else {
            return;
        };
        let p = &self.players[pi];
        if dist(p.x, p.y, npc.x, npc.y) > INTERACT_RANGE {
            self.notice(pi, 0, format!("{} is too far away.", npc.name));
            return;
        }
        if content::shop::is_job_master(npc_id) {
            self.players[pi].talking = None;
            self.notice(pi, 0, format!("{}: {}", npc.name, npc.talk[0].1[0]));
            self.send_job(pi, npc_id);
            return;
        }
        if content::shop::is_pande(npc_id) {
            self.players[pi].talking = None;
            self.notice(pi, 0, format!("{}: {}", npc.name, npc.talk[0].1[0]));
            self.send_shop(pi, npc_id);
            self.send_attune_rules(pi);
            self.send_grades(pi);
            return;
        }
        if content::shop::is_trader(npc_id) {
            self.players[pi].talking = None;
            self.notice(pi, 0, format!("{}: {}", npc.name, npc.talk[0].1[0]));
            self.send_shop(pi, npc_id);
            return;
        }
        let race = p.race;
        let (ready, offer) = (
            p.active
                .iter()
                .find(|q| q.ready && quest::def_of(q).is_some_and(|d| d.turn_in == npc_id))
                .copied(),
            quest::next_offer(race, npc_id, &p.done, &p.active).or_else(|| {
                quest::trial_offer(p.class, p.job_tier, npc_id, &p.done, &p.active)
            }),
        );
        let in_progress = p
            .active
            .iter()
            .find(|q| {
                !q.ready
                    && quest::def_of(q).is_some_and(|d| d.giver == npc_id || d.turn_in == npc_id)
            })
            .copied();
        let level = p.level;
        let flags = p.flags.clone();
        self.players[pi].talking = Some(npc_id);

        let (lines, action, quest_id, reward): (Vec<String>, u8, u16, String) =
            if let Some(q) = ready {
                let d = quest::def_of(&q).unwrap();
                if d.choices.is_empty() {
                    (strings(d.complete), 2, d.id, reward_text(d))
                } else {
                    let labels: Vec<&str> = d.choices.iter().map(|c| c.label).collect();
                    (strings(d.complete), 3, d.id, labels.join("|"))
                }
            } else if let Some(d) = offer.filter(|d| level + 1 >= d.level) {
                (strings(d.offer), 1, d.id, reward_text(d))
            } else if let Some(d) = offer {
                (
                    vec![format!(
                        "You are not ready for this yet. Come back when you have reached level {}.",
                        d.level - 1
                    )],
                    0,
                    0,
                    String::new(),
                )
            } else if let Some(q) = in_progress {
                (
                    strings(quest::def_of(&q).unwrap().progress),
                    0,
                    0,
                    String::new(),
                )
            } else {
                let lines = npc
                    .talk
                    .iter()
                    .find(|(f, _)| !f.is_empty() && flags.contains(f))
                    .or_else(|| npc.talk.iter().find(|(f, _)| f.is_empty()))
                    .map(|(_, l)| strings(l))
                    .unwrap_or_default();
                (lines, 0, 0, String::new())
            };
        self.push(
            pi,
            ServerMsg::Dialogue {
                npc: NPC_BASE + npc_id as u32,
                speaker: npc.name.into(),
                title: npc.title.into(),
                lines,
                action,
                quest: quest_id,
                reward,
            },
        );
    }

    fn accept(&mut self, pi: usize, quest_id: u16) {
        let Some(npc_id) = self.players[pi].talking else {
            return;
        };
        let Some(npc) = story::npc(npc_id) else {
            return;
        };
        let p = &self.players[pi];
        if dist(p.x, p.y, npc.x, npc.y) > INTERACT_RANGE + 1.0 {
            return;
        }
        let Some(def) = quest::next_offer(p.race, npc_id, &p.done, &p.active)
            .or_else(|| quest::trial_offer(p.class, p.job_tier, npc_id, &p.done, &p.active))
            .filter(|d| d.id == quest_id && p.level + 1 >= d.level)
        else {
            return;
        };
        let st = quest::begin(def);
        self.players[pi].active.push(st);
        let target = self.step_target(pi, &st);
        self.push(pi, quest_log(&st, target));
        self.notice(pi, 0, format!("Quest accepted: {}", def.name));
        self.send_markers(pi);
    }

    fn turn_in(&mut self, pi: usize, quest_id: u16, choice: Option<u8>) {
        let Some(npc_id) = self.players[pi].talking else {
            return;
        };
        let Some(def) = story::quest(quest_id) else {
            return;
        };
        let p = &self.players[pi];
        let Some(npc) = story::npc(npc_id) else {
            return;
        };
        let ready = p.active.iter().any(|q| q.quest == quest_id && q.ready);
        if !ready || def.turn_in != npc_id || dist(p.x, p.y, npc.x, npc.y) > INTERACT_RANGE + 1.0 {
            return;
        }
        // A quest with choices must be answered with a valid choice; a plain quest ignores one.
        let picked = match (def.choices.is_empty(), choice) {
            (true, _) => None,
            (false, Some(c)) if (c as usize) < def.choices.len() => Some(def.choices[c as usize]),
            _ => return,
        };
        let cid = p.id;
        // Quest items are consumed; the reward is minted through the ledger.
        for s in def.steps {
            if let story::Step::Collect { item, .. } = s.step {
                self.players[pi].items.retain(|s| s.id != item);
            }
        }
        self.players[pi].active.retain(|q| q.quest != quest_id);
        self.players[pi].done.push(quest_id);
        self.players[pi].flags.push(def.flag);
        let reward = picked.map(|c| c.item).unwrap_or(def.reward_item);
        if let Some(c) = picked {
            self.players[pi].flags.push(c.flag);
            self.notice(pi, 2, c.echo);
        }
        self.ledger.mint(cid, reward, &format!("quest:{quest_id}"));
        self.add_item_why(pi, reward, 1, "quest reward");
        self.push(
            pi,
            ServerMsg::QuestLog {
                quest: quest_id,
                title: def.name.into(),
                text: String::new(),
                progress: 0,
                goal: 0,
                status: 2,
                x: 0.0,
                y: 0.0,
                radius: 0.0,
            },
        );
        self.notice(
            pi,
            0,
            format!("Quest complete: {}  (+{} XP)", def.name, def.xp),
        );
        if let Some(next) = story::next_quest(def).filter(|n| story::playable(n)) {
            if let Some(g) = story::npc(next.giver) {
                self.notice(pi, 0, format!("Next: seek {}, {}.", g.name, g.title));
            }
        }
        self.add_xp(pi, def.xp);
        let hp_cap = self.players[pi].max_hp();
        self.players[pi].hp = hp_cap.min(self.players[pi].hp.max(1));
        self.send_inventory(pi);
        self.send_grades(pi);
        self.send_markers(pi);
    }

    fn use_node(&mut self, pi: usize, node_id: u16) {
        let Some(node) = story::NODES
            .iter()
            .find(|n| n.id == node_id && self.zone.nodes.contains(&n.id))
        else {
            return;
        };
        let p = &self.players[pi];
        if dist(p.x, p.y, node.x, node.y) > NODE_RANGE {
            self.notice(pi, 0, "Step closer.");
            return;
        }
        match quest::wants_channel(&p.active, node_id) {
            Some(secs) if p.channel.is_none() => {
                let end = self.tick + secs as u64 * TICK_HZ;
                self.players[pi].channel = Some(Channel { node: node_id, end, mine: false });
                self.players[pi].dir = (0.0, 0.0);
                self.push(
                    pi,
                    ServerMsg::Channel {
                        secs: secs.min(255) as u8,
                    },
                );
                self.notice(
                    pi,
                    0,
                    format!("You press your palm to the {}. Hold still.", node.name),
                );
            }
            Some(_) => {}
            // No quest needs this node: the Vein still answers, one grain at a time.
            None => self.mine_node(pi, node_id),
        }
    }

    /// Start a mining channel at a quiet node. Refused (with a reason) while the node rests or the daily cap is met.
    fn mine_node(&mut self, pi: usize, node_id: u16) {
        if self.players[pi].channel.is_some() {
            return;
        }
        let Some(node) = story::NODES.iter().find(|n| n.id == node_id) else { return };
        if self.tick < self.node_ready.get(&node_id).copied().unwrap_or(0) {
            self.notice(pi, 0, "The Vein is still gathering here. Let it rest.");
            return;
        }
        let day = day_number();
        let token = self.players[pi].token;
        let entry = self.grain_day.entry(token).or_insert((day, 0));
        if entry.0 != day {
            *entry = (day, 0);
        }
        if entry.1 >= GRAIN_DAY_CAP {
            self.notice(pi, 0, "You have drawn enough grain today. The Vein needs its rest.");
            return;
        }
        let end = self.tick + MINE_SECS as u64 * TICK_HZ;
        self.players[pi].channel = Some(Channel { node: node_id, end, mine: true });
        self.players[pi].dir = (0.0, 0.0);
        self.push(pi, ServerMsg::Channel { secs: MINE_SECS });
        self.notice(pi, 0, format!("The {} answers. Hold still and let the grain gather.", node.name));
    }

    /// A mining channel finished: one grain, a minute of rest for the node, one off the daily tally.
    fn mine_done(&mut self, pi: usize, node_id: u16) {
        self.node_ready.insert(node_id, self.tick + NODE_COOLDOWN_TICKS);
        let day = day_number();
        let token = self.players[pi].token;
        let entry = self.grain_day.entry(token).or_insert((day, 0));
        if entry.0 != day {
            *entry = (day, 0);
        }
        entry.1 = entry.1.saturating_add(1);
        self.vein_stir += 1;
        self.add_item_why(pi, story::MUSTIKA_GRAIN, 1, "vein mining");
        self.notice(pi, 0, "A grain of the Vein cools in your palm.");
        self.send_inventory(pi);
    }

    fn markers(&self, pi: usize) -> Vec<NpcInfo> {
        let p = &self.players[pi];
        story::NPCS
            .iter()
            .filter(|n| self.zone.npcs.contains(&n.id))
            .map(|n| {
                let ready = p
                    .active
                    .iter()
                    .any(|q| q.ready && quest::def_of(q).is_some_and(|d| d.turn_in == n.id));
                let offer = quest::next_offer(p.race, n.id, &p.done, &p.active)
                    .or_else(|| quest::trial_offer(p.class, p.job_tier, n.id, &p.done, &p.active))
                    .is_some_and(|d| p.level + 1 >= d.level);
                let busy = p.active.iter().any(|q| {
                    !q.ready
                        && quest::def_of(q).is_some_and(|d| d.giver == n.id || d.turn_in == n.id)
                });
                let marker = if ready {
                    2
                } else if offer {
                    1
                } else if busy {
                    3
                } else {
                    0
                };
                NpcInfo {
                    id: NPC_BASE + n.id as u32,
                    name: n.name.into(),
                    title: n.title.into(),
                    x: n.x,
                    y: n.y,
                    marker,
                }
            })
            .collect()
    }

    fn nodes(&self) -> Vec<NodeInfo> {
        story::NODES
            .iter()
            .filter(|n| self.zone.nodes.contains(&n.id))
            .map(|n| NodeInfo {
                id: NODE_BASE + n.id as u32,
                name: n.name.into(),
                x: n.x,
                y: n.y,
            })
            .collect()
    }

    fn send_markers(&mut self, pi: usize) {
        let msg = ServerMsg::Npcs {
            npcs: self.markers(pi),
            nodes: self.nodes(),
        };
        self.push(pi, msg);
    }

    /// Where the current quest step wants the character: the node, the next wind-banner, the nearest living
    /// monster of the hunted kind (or its spawn cluster when none is up), and the giver once ready to turn in.
    fn step_target(&self, pi: usize, q: &QuestState) -> Option<(f32, f32, f32)> {
        let def = quest::def_of(q)?;
        if q.ready {
            let n = story::npc(def.turn_in)?;
            return Some((n.x, n.y, 6.0));
        }
        let step = quest::current(q)?;
        let p = &self.players[pi];
        match step.step {
            story::Step::Channel { node, .. } => story::NODES
                .iter()
                .find(|n| n.id == node)
                .map(|n| (n.x, n.y, 5.0)),
            story::Step::Reach { x, y, radius } => Some((x, y, radius.max(4.0))),
            story::Step::Run { points, .. } => points
                .get(q.progress as usize)
                .map(|&(x, y, r)| (x, y, r.max(4.0))),
            // A cast step has no world target: the trial text names the ring and the skill.
            story::Step::Cast { .. } => None,
            story::Step::Kill { mob, .. } | story::Step::Collect { mob, .. } => {
                let mut best = None;
                let mut bd = f32::INFINITY;
                for m in &self.mobs {
                    if m.kind != mob || m.hp == 0 {
                        continue;
                    }
                    let d = (m.x - p.x) * (m.x - p.x) + (m.y - p.y) * (m.y - p.y);
                    if d < bd {
                        bd = d;
                        best = Some((m.x, m.y, 8.0));
                    }
                }
                best.or_else(|| {
                    self.zone
                        .clusters
                        .iter()
                        .find(|c| c.kind == mob)
                        .map(|c| (c.x, c.y, c.radius.max(8.0)))
                })
            }
        }
    }

    fn send_skills(&mut self, pi: usize) {
        let class = self.players[pi].class;
        let uses = self.players[pi].skill_uses;
        let mut skills: Vec<SkillInfo> = content::SKILLS
            .iter()
            .chain(content::SPECIALIST_SKILLS)
            .filter(|s| (s.class == 0 && s.job == content::base_job(class)) || s.class as u16 == class)
            .filter(|s| s.kind != Kind::Todo)
            .map(|s| {
                let u = uses[content::slot(s.id).min(15)];
                SkillInfo {
                    id: s.id,
                    name: s.name.into(),
                    level: s.level as u8,
                    cooldown_ms: s.cooldown_ms,
                    cost: content::rank_cost(content::rank_for(u), s.cost) as u16,
                    range: s.range as u16,
                    target: target_rule(s.kind),
                    rank: content::rank_for(u),
                    uses: u,
                    next: content::next_rank_uses(u),
                }
            })
            .collect();
        skills.push(SkillInfo {
            id: content::SKILL_JAMU,
            name: "Jamu".into(),
            level: 1,
            cooldown_ms: content::JAMU_COOLDOWN_MS,
            cost: 0,
            range: 0,
            target: 0,
            rank: 1,
            uses: 0,
            next: 0,
        });
        self.push(pi, ServerMsg::Skills { skills });
    }

    /// `uid` is the instance id of this bag entry; shop goods are definitions, not instances, and pass 0.
    fn item_info(id: u32, uid: u32, count: u32) -> Option<ItemInfo> {
        story::item(id).map(|d| ItemInfo {
            id,
            uid,
            name: d.name.into(),
            desc: d.desc.into(),
            count,
            quest_item: d.quest_item,
            slot: d.slot,
            level: d.level.min(255) as u8,
            hp: d.bonus_max_hp.min(65535) as u16,
            dmg: d.bonus_damage.min(65535) as u16,
            def: d.defense.min(65535) as u16,
            classes: d.classes,
            wtype: d.wtype,
            usable: d.use_hp + d.use_fp + d.use_energy > 0,
            sell: story::sell_price(d),
            tier: gear::family_tier(d.family).min(9) as u8,
        })
    }

    fn send_inventory(&mut self, pi: usize) {
        let all: Vec<ItemInfo> =
            self.players[pi].items.iter().filter_map(|s| Self::item_info(s.id, s.uid, s.count)).collect();
        let chunks: Vec<&[ItemInfo]> = if all.is_empty() {
            vec![&[][..]]
        } else {
            all.chunks(INVENTORY_CHUNK).collect()
        };
        let n = chunks.len();
        for (c, items) in chunks.into_iter().enumerate() {
            self.push(
                pi,
                ServerMsg::Inventory {
                    chunk: c as u8,
                    last: c + 1 == n,
                    items: items.to_vec(),
                },
            );
        }
    }

    /// Mob kinds that actually appear in this zone (keeps the Zone packet small).
    fn zone_mob_kinds(&self) -> Vec<&'static MobDef> {
        let mut kinds: Vec<u16> = self.mobs.iter().map(|m| m.kind).collect();
        kinds.sort_unstable();
        kinds.dedup();
        kinds.into_iter().filter_map(zone::mob_def).collect()
    }

    /// Tells every player in the zone who else is here. Sent on join, leave and portal transfer; cheap (a few dozen bytes a name).
    /// Sends the whole name list to one player, in chunks that each fit one datagram. Names are capped at 16
    /// characters, so 40 entries per chunk stays well inside `MAX_PACKET`.
    fn send_name_list(&mut self, pi: usize) {
        const PER_CHUNK: usize = 40;
        let names: Vec<(u32, String)> = self.players.iter().map(|p| (p.id, p.name.clone())).collect();
        let total = names.len();
        let mut chunk = 0u8;
        let mut at = 0usize;
        loop {
            let end = (at + PER_CHUNK).min(total);
            let part: Vec<(u32, String)> = names[at..end].to_vec();
            let last = end == total;
            self.push(pi, ServerMsg::PlayerNames { full: true, chunk, last, names: part });
            at = end;
            chunk = chunk.wrapping_add(1);
            if last {
                break;
            }
        }
    }

    /// Queues a name event (`Some` on arrival, `None` when they leave). Flushed with the rest of the tick's events.
    fn broadcast_name(&mut self, id: u32, name: Option<&str>) {
        self.name_events.push((id, name.map(str::to_string)));
    }

    /// Tells the zone about this tick's arrivals and departures: one datagram per 40 entries reached every player,
    /// instead of one broadcast per event. A 50-join tick used to push 50 packets per player.
    fn flush_name_events(&mut self) {
        if self.name_events.is_empty() || self.players.is_empty() {
            return;
        }
        const PER_CHUNK: usize = 40;
        let events = std::mem::take(&mut self.name_events);
        for (n, part) in events.chunks(PER_CHUNK).enumerate() {
            let names: Vec<(u32, String)> = part
                .iter()
                .map(|(id, name)| (*id, name.clone().unwrap_or_default()))
                .collect();
            let msg = ServerMsg::PlayerNames {
                full: false,
                chunk: n as u8,
                last: (n + 1) * PER_CHUNK >= events.len(),
                names,
            };
            for i in 0..self.players.len() {
                let a = self.players[i].addr;
                self.outbox.push((a, msg.clone()));
            }
        }
        self.name_events = events;
        self.name_events.clear();
    }

    /// Everything a joining client needs once, so the client holds no content tables.
    fn send_world_info(&mut self, pi: usize) {
        self.push(
            pi,
            ServerMsg::Zone {
                name: self.zone.name.into(),
                landmarks: self
                    .zone
                    .landmarks
                    .iter()
                    .map(|l| LandmarkInfo {
                        name: l.name.into(),
                        x: l.x,
                        y: l.y,
                        radius: l.radius,
                    })
                    // every portal is also a landmark named "Portal: ...": the client draws the gate and the minimap marks it
                    .chain(self.zone.portals.iter().map(|p| LandmarkInfo { name: p.name.into(), x: p.x, y: p.y, radius: 3.0 }))
                    .collect(),
                mobs: self
                    .zone_mob_kinds()
                    .into_iter()
                    .map(|m| MobKindInfo {
                        kind: m.id,
                        name: m.name.into(),
                        level: m.level as u8,
                        boss: m.boss,
                    })
                    .collect(),
                arena: self
                    .zone
                    .named
                    .iter()
                    .find_map(|&(k, x, y)| zone::mob_def(k).and_then(|d| d.pit).map(|p| ArenaInfo { x, y, radius: p.arena_radius })),
            },
        );
        self.send_skills(pi);
        self.send_markers(pi);
        self.send_inventory(pi);
        self.send_bags(pi);
        self.send_wallet(pi);
        self.send_equipment(pi);
        self.send_mastery(pi);
        // The upgrade tables ride along once, so a character's +n tooltip still shows real percentages away from a Pande.
        self.send_attune_rules(pi);
        // The Penjaga slot and its rules: the client draws the medallion even before the stone is bound.
        self.send_spirit_rules(pi);
        self.send_spirit(pi);
        self.notice(pi, 0, self.zone.intro);
    }

    // ------------------------------------------------------------------ the tick

    pub fn tick(&mut self) {
        self.tick += 1;
        let tick = self.tick;
        self.hello_budget = HELLOS_PER_TICK;
        let dt = 1.0 / TICK_HZ as f32;

        // Evict idle players (swap_remove keeps the index maps consistent). O(P).
        let mut i = self.players.len();
        while i > 0 {
            i -= 1;
            if tick - self.players[i].last_seen > IDLE_TICKS {
                self.remove_at(i);
            }
        }

        for pi in 0..self.players.len() {
            self.tick_player(pi, tick, dt);
        }

        // Rebuild the player grid (cells keep their capacity: no allocation in steady state).
        for c in &mut self.player_grid {
            c.clear();
        }
        for (idx, p) in self.players.iter().enumerate() {
            let (cx, cy) = cell_of(p.x, p.y);
            self.player_grid[cy * GRID_N + cx].push(idx as u32);
        }

        self.tick_fx(tick);
        for mi in 0..self.mobs.len() {
            self.tick_mob(mi, tick, dt);
        }
        self.trim_trades(tick);
        self.trim_parties(tick);
        // The roster rides once a second so a member's bar follows their HP without a message per hit.
        if tick % TICK_HZ == 0 {
            for pp in 0..self.parties.len() {
                self.send_party(pp);
            }
        }

        for c in &mut self.mob_grid {
            c.clear();
        }
        for (i, m) in self.mobs.iter().enumerate() {
            if m.hp > 0 {
                let (cx, cy) = cell_of(m.x, m.y);
                self.mob_grid[cy * GRID_N + cx].push(i as u32);
            }
        }

        // Vitals to the owner when they changed, staggered so the load spreads over 3 ticks.
        for pi in 0..self.players.len() {
            let p = &self.players[pi];
            let max_hp = p.max_hp();
            let (into, need) = p.xp_into_level();
            let cur = (
                p.hp,
                p.resource,
                p.level as u8,
                into,
                p.energy.round() as u8,
                p.job_tier,
            );
            if cur != p.sent && (tick + p.id as u64) % 3 == 0 {
                let msg = ServerMsg::SelfState {
                    hp: p.hp,
                    max_hp,
                    resource: p.resource,
                    level: p.level as u8,
                    xp: into,
                    xp_next: need,
                    max_fp: p.max_fp(),
                    energy: p.energy.round() as u8,
                    job_tier: p.job_tier,
                };
                self.players[pi].sent = cur;
                self.push(pi, msg);
            }
            self.players[pi].view_max_hp = max_hp.min(u16::MAX as u32) as u16;
        }

        self.flush_name_events();
    }

    fn tick_player(&mut self, pi: usize, tick: u64, dt: f32) {
        let mut events = Vec::new();
        let mut done_node: Option<u16> = None;
        let mut mined: Option<u16> = None;
        let caster_pos = self.players[pi].repair.and_then(|r| {
            self.by_id
                .get(&r.caster)
                .map(|&ci| (self.players[ci].x, self.players[ci].y))
        });
        {
            let p = &mut self.players[pi];
            p.tokens = (p.tokens + BUCKET_REFILL).min(BUCKET_MAX);
            if let Some(t) = p.dead_until {
                if tick >= t {
                    p.dead_until = None;
                    p.hp = p.max_hp();
                    p.x = self.zone.spawn.0;
                    p.y = self.zone.spawn.1;
                    p.shield = (0, 0);
                    p.link = None;
                    p.repair = None;
                    p.resource = p.max_fp();
                    self.outbox.push((
                        p.addr,
                        ServerMsg::Notice {
                            kind: 0,
                            text: "You wake at the hub of the reach. The lamp is warm.".into(),
                        },
                    ));
                } else {
                    return;
                }
            }
            let moving = p.dir != (0.0, 0.0);
            let mut speed = if tick < p.speed_until {
                SPEED * 1.7
            } else {
                SPEED
            };
            if p.running && moving && !p.exhausted && p.energy > 0.0 {
                speed *= RUN_MULT;
                p.energy -= RUN_COST * dt;
                if p.energy <= 0.0 {
                    p.energy = 0.0;
                    p.exhausted = true;
                }
            } else {
                let regen = if moving { ENERGY_REGEN_WALK } else { ENERGY_REGEN_STAND };
                p.energy = (p.energy + regen * dt).min(ENERGY_MAX);
                if p.exhausted && p.energy >= EXHAUST_RECOVER {
                    p.exhausted = false;
                }
            }
            // Test mode only: LEMURIAN_GM speeds the body up so a verification bot spends its time on quest
            // steps, not on the walk between them. Default 1.0 (off); see the field's doc comment.
            speed *= self.gm_speed;
            p.x = (p.x + p.dir.0 * speed * dt).clamp(-MAP_HALF, MAP_HALF);
            p.y = (p.y + p.dir.1 * speed * dt).clamp(-MAP_HALF, MAP_HALF);
            // Portals: stand in the ring for one second to go through (soft level gate with a message).
            let mut in_ring = false;
            if tick >= p.portal_lock_until {
                for pt in self.zone.portals {
                    if dist(p.x, p.y, pt.x, pt.y) <= pt.radius {
                        in_ring = true;
                        if p.level < pt.min_level {
                            if p.portal_ticks % (TICK_HZ as u32 * 3) == 0 {
                                self.outbox.push((p.addr, ServerMsg::Notice { kind: 4, text: format!("The portal is quiet. It answers from level {}.", pt.min_level) }));
                            }
                            p.portal_ticks += 1;
                        } else {
                            p.portal_ticks += 1;
                            if p.portal_ticks >= TICK_HZ as u32 {
                                p.portal_ticks = 0;
                                p.portal_lock_until = tick + TICK_HZ * 4;
                                self.transfers.push((p.addr, pt.to, pt.to_x, pt.to_y));
                            }
                        }
                        break;
                    }
                }
            }
            if !in_ring {
                p.portal_ticks = 0;
            }
            if let Some(r) = p.repair {
                // Field Repair: heals each second; breaks if the engineer walks more than 3 m from where they started.
                let broken = tick >= r.until
                    || caster_pos.is_none_or(|(cx, cy)| dist(cx, cy, r.cx, r.cy) > 3.0);
                if broken {
                    p.repair = None;
                } else if tick >= r.next {
                    let heal = (p.max_hp() * r.pct / 100).max(1);
                    p.hp = (p.hp + heal).min(p.max_hp());
                    p.repair = Some(Repair {
                        next: r.next + TICK_HZ,
                        ..r
                    });
                }
            }
            if tick % 10 == 0 {
                // FP regenerates faster out of combat (4/s) than in it (2/s)
                let rest = tick.saturating_sub(p.last_hurt) > COMBAT_REST_TICKS;
                p.resource = (p.resource + if rest { 2 } else { 1 }).min(p.max_fp());
            }
            if tick % 20 == 0 && tick.saturating_sub(p.last_hurt) > COMBAT_REST_TICKS {
                let heal = (p.max_hp() * 3 / 100).max(1);
                p.hp = (p.hp + heal).min(p.max_hp());
            }
            if tick >= p.overclock_until && p.overclock_until != 0 {
                p.overclock_until = 0;
                p.penalty_casts = 3;
            }
            if let Some(c) = &p.channel {
                if moving {
                    let a = p.addr;
                    p.channel = None;
                    self.outbox.push((a, ServerMsg::Channel { secs: 0 }));
                    self.outbox.push((
                        a,
                        ServerMsg::Notice {
                            kind: 4,
                            text: "You moved. The thread is lost. Begin again.".into(),
                        },
                    ));
                } else if tick >= c.end {
                    let node = c.node;
                    let mine = c.mine;
                    p.channel = None;
                    self.outbox.push((p.addr, ServerMsg::Channel { secs: 0 }));
                    if mine {
                        mined = Some(node);
                    } else {
                        quest::on_channel(&mut p.active, node, &mut events);
                        done_node = Some(node);
                    }
                }
            }
            if tick % 5 == 0 {
                let (x, y) = (p.x, p.y);
                quest::on_position(&mut p.active, x, y, tick, &mut events);
            }
        }
        if !events.is_empty() {
            self.apply_events(pi, events);
        }
        // The Cold Hearth wakes a wave of slag imps that hunt the player who relit it.
        if done_node == Some(story::NODE_COLD_HEARTH) {
            self.activate_wave(pi);
        }
        if let Some(node) = mined {
            self.mine_done(pi, node);
        }
        self.spirit_rest(pi);
    }

    /// Turrets shoot the nearest mob in reach; ground zones burn every mob inside. Owned by a player, credited to them.
    fn tick_fx(&mut self, tick: u64) {
        self.turrets.retain(|t| t.until > tick);
        self.fx.retain(|f| f.until > tick);
        for ti in 0..self.turrets.len() {
            if tick < self.turrets[ti].next {
                continue;
            }
            let (x, y, reach, owner, dmg, every) = {
                let t = &self.turrets[ti];
                (t.x, t.y, t.reach, t.owner, t.dmg, t.every)
            };
            self.turrets[ti].next = tick + every.max(1);
            let nearest = self
                .mobs
                .iter()
                .enumerate()
                .filter(|(_, m)| m.hp > 0 && !m.def.duel && dist(x, y, m.x, m.y) <= reach)
                .min_by(|a, b| dist(x, y, a.1.x, a.1.y).total_cmp(&dist(x, y, b.1.x, b.1.y)))
                .map(|(i, _)| i);
            if let Some(mi) = nearest {
                self.hit_mob_owner(owner, mi, dmg);
            }
        }
        for fi in 0..self.fx.len() {
            if tick < self.fx[fi].next {
                continue;
            }
            let (x, y, r, owner, dmg, every) = {
                let f = &self.fx[fi];
                (f.x, f.y, f.radius, f.owner, f.dmg, f.every)
            };
            self.fx[fi].next = tick + every.max(1);
            let inside: Vec<usize> = (0..self.mobs.len())
                .filter(|&i| self.mobs[i].hp > 0 && dist(x, y, self.mobs[i].x, self.mobs[i].y) <= r)
                .collect();
            for mi in inside {
                self.hit_mob_owner(owner, mi, dmg);
            }
        }
    }

    /// Wakes the zone's dormant forge-wave mobs next to the hearth and sets them on this player.
    fn activate_wave(&mut self, pi: usize) {
        let pid = self.players[pi].id;
        let (wx, wy) = self.zone.wave_at;
        let mut k = 0.0f32;
        let mut woke = 0;
        for m in self.mobs.iter_mut().filter(|m| m.wave && m.hp == 0) {
            m.hp = m.def.hp;
            m.max_hp = m.def.hp;
            m.x = wx + (k * 1.7).cos() * 3.5;
            m.y = wy + (k * 1.7).sin() * 3.5;
            m.home = (wx, wy);
            m.target = Some(pid);
            m.ledger.clear();
            m.race_damage = [0; RACE_SLOTS];
            k += 1.0;
            woke += 1;
        }
        if woke > 0 {
            self.notice(
                pi,
                4,
                "Slag boils over the lip of the hearth. Imps crawl out!",
            );
        }
    }

    fn tick_mob(&mut self, mi: usize, tick: u64, dt: f32) {
        // Respawn / dormant.
        if self.mobs[mi].hp == 0 {
            let m = &mut self.mobs[mi];
            if !m.add && !m.wave && m.respawn_at.is_some_and(|t| tick >= t) {
                m.max_hp = m.def.hp;
                m.hp = m.max_hp;
                m.x = m.home.0;
                m.y = m.home.1;
                m.respawn_at = None;
                m.target = None;
                m.phase = 0;
                m.enrage_at = 0;
                m.pulse_at = 0;
                m.pulse_warned = false;
                m.burn = None;
                m.taunt = None;
                m.tether_until = 0;
                m.ledger.clear();
                m.race_damage = [0; RACE_SLOTS];
                m.participants = 0;
                m.recount_at = 0;
            }
            return;
        }
        // Burn damage over time, owned by whoever lit it.
        if let Some(b) = self.mobs[mi].burn {
            if tick >= b.until {
                self.mobs[mi].burn = None;
            } else if tick >= b.next {
                self.mobs[mi].burn = Some(Burn {
                    next: b.next + TICK_HZ,
                    ..b
                });
                self.hit_mob_owner(b.owner, mi, b.dmg);
                if self.mobs[mi].hp == 0 {
                    return;
                }
            }
        }
        // Pit bosses scale and regenerate every second, whatever their aggro state.
        if self.mobs[mi].def.pit.is_some() {
            self.pit_tick(mi, tick);
        }
        // Spirit Tether: the mob stands confused.
        if tick < self.mobs[mi].tether_until {
            self.mobs[mi].state = 0;
            self.mobs[mi].target = None;
            return;
        }
        let (mx, my, home, def, aggro_r) = {
            let m = &self.mobs[mi];
            (m.x, m.y, m.home, m.def, m.def.aggro)
        };
        let leash = if let Some(pit) = def.pit {
            pit.arena_radius
        } else if def.boss {
            70.0
        } else {
            (aggro_r * 3.0).max(30.0)
        };

        // Resolve the current target.
        let mut target_pi = self.mobs[mi]
            .target
            .and_then(|id| self.by_id.get(&id).copied())
            .filter(|&pi| self.players[pi].alive());
        if let Some(pi) = target_pi {
            let p = &self.players[pi];
            if dist(home.0, home.1, p.x, p.y) > leash {
                target_pi = None; // evade: the player outran the leash
            }
        }
        // Taunt Pulse overrides the target for a short while, but only from inside the leash.
        if let Some((tid, until)) = self.mobs[mi].taunt {
            if tick >= until {
                self.mobs[mi].taunt = None;
            } else if let Some(&ti) = self.by_id.get(&tid) {
                let p = &self.players[ti];
                if p.alive() && dist(home.0, home.1, p.x, p.y) <= leash {
                    target_pi = Some(ti);
                }
            }
        }
        // Acquire: idle mobs look around every 4th tick, staggered by index.
        if target_pi.is_none()
            && !self.mobs[mi].add
            && !self.mobs[mi].wave
            && (tick as usize + mi) % 4 == 0
        {
            target_pi = self.nearest_player(mx, my, aggro_r);
        }
        self.mobs[mi].target = target_pi.map(|pi| self.players[pi].id);

        let enraged = self.mobs[mi].enrage_at != 0 && tick >= self.mobs[mi].enrage_at;
        match target_pi {
            Some(pi) => {
                let (px, py) = (self.players[pi].x, self.players[pi].y);
                let d = dist(mx, my, px, py);
                let stop = if def.range > 5.0 {
                    def.range * 0.85
                } else {
                    def.range * 0.8
                };
                let speed = def.speed * if enraged { 1.3 } else { 1.0 };
                let m = &mut self.mobs[mi];
                if d > stop {
                    let step = (speed * dt).min(d - stop).max(0.0);
                    m.x += (px - mx) / d * step;
                    m.y += (py - my) / d * step;
                    m.state = 1;
                } else if tick >= m.next_attack {
                    m.next_attack = tick + (def.attack_ms as u64 * TICK_HZ).div_ceil(1000);
                    m.state = 2;
                    let dmg = def.damage * if enraged { 2 } else { 1 };
                    let id = m.id;
                    self.damage_player(pi, dmg, id);
                } else if self.mobs[mi].state == 2
                    && tick + 1 < self.mobs[mi].next_attack.saturating_sub(10)
                {
                    self.mobs[mi].state = 1;
                }
                if def.boss {
                    self.boss_phases(mi, tick);
                }
            }
            None => {
                let m = &mut self.mobs[mi];
                let d = dist(m.x, m.y, home.0, home.1);
                m.state = 0;
                if d > 0.5 {
                    let step = (def.speed * 1.6 * dt).min(d);
                    m.x += (home.0 - m.x) / d * step;
                    m.y += (home.1 - m.y) / d * step;
                } else {
                    // Fully healed once back home, at the unscaled maximum; the next fight scales again.
                    m.max_hp = m.def.hp;
                    m.hp = m.max_hp;
                    m.participants = 0;
                    m.recount_at = 0;
                    if m.phase != 0 || m.pulse_at != 0 {
                        m.phase = 0;
                        m.enrage_at = 0;
                        m.pulse_at = 0;
                        m.pulse_warned = false;
                        for a in self.mobs.iter_mut().filter(|a| a.add) {
                            a.hp = 0;
                            a.target = None;
                        }
                    }
                    self.mobs[mi].ledger.clear();
                    self.mobs[mi].race_damage = [0; RACE_SLOTS];
                }
            }
        }
    }

    /// Pit boss upkeep, once a second (staggered by mob id): recount active participants, scale HP upward only,
    /// and regenerate continuously. Scaling is grow-only because leaving the fight must not be rewarded.
    fn pit_tick(&mut self, mi: usize, tick: u64) {
        let Some(pit) = self.mobs[mi].def.pit else {
            return;
        };
        if self.mobs[mi].recount_at > tick {
            return;
        }
        self.mobs[mi].recount_at = tick + TICK_HZ;
        let (hx, hy) = self.mobs[mi].home;
        let window = TICK_HZ * pit.active_secs as u64;
        let count = self.mobs[mi]
            .ledger
            .iter()
            .filter(|e| tick.saturating_sub(e.last_tick) <= window)
            .filter(|e| {
                self.by_id.get(&e.id).is_some_and(|&pi| {
                    let p = &self.players[pi];
                    p.alive() && dist(p.x, p.y, hx, hy) <= pit.arena_radius + ARENA_SLACK
                })
            })
            .count() as u32;
        let max_hp = self.mobs[mi].def.hp.saturating_add(
            pit.hp_per_player
                .saturating_mul(count.min(pit.max_participants)),
        );
        self.mobs[mi].participants = count;
        if max_hp > self.mobs[mi].max_hp {
            let gain = max_hp - self.mobs[mi].max_hp;
            self.mobs[mi].max_hp = max_hp;
            self.mobs[mi].hp = (self.mobs[mi].hp + gain).min(max_hp);
        }
        let bp = if count >= pit.min_group {
            pit.regen_bp
        } else {
            pit.under_manned_regen_bp
        } as u64;
        let hp = self.mobs[mi].hp;
        let max_hp = self.mobs[mi].max_hp;
        if hp < max_hp {
            let per_sec = (max_hp as u64 * bp / 10_000).max(1) as u32;
            self.mobs[mi].hp = (hp + per_sec).min(max_hp);
        }
    }

    /// Ids of everyone in a mob's ledger, in first-hit order.
    fn ledger_ids(&self, mi: usize) -> Vec<u32> {
        self.mobs[mi].ledger.iter().map(|e| e.id).collect()
    }

    /// Sends a boss line to every player in `ids` still in this world.
    fn warn_damagers(&mut self, ids: &[u32], text: &str) {
        for &id in ids {
            if let Some(&pi) = self.by_id.get(&id) {
                self.notice(pi, 4, text.to_string());
            }
        }
    }

    fn nearest_player(&self, x: f32, y: f32, radius: f32) -> Option<usize> {
        let (cx, cy) = cell_of(x, y);
        let mut best: Option<(f32, usize)> = None;
        for gy in cy.saturating_sub(1)..=(cy + 1).min(GRID_N - 1) {
            for gx in cx.saturating_sub(1)..=(cx + 1).min(GRID_N - 1) {
                for &pi in &self.player_grid[gy * GRID_N + gx] {
                    let p = &self.players[pi as usize];
                    if !p.alive() {
                        continue;
                    }
                    let d = dist(x, y, p.x, p.y);
                    if d <= radius && best.is_none_or(|(bd, _)| d < bd) {
                        best = Some((d, pi as usize));
                    }
                }
            }
        }
        best.map(|(_, pi)| pi)
    }

    /// Boss script. Phase 1 (at `def.phases.0` % HP) calls the adds, phase 2 (`.1` %) enrages after 90 s.
    /// Every pit boss also hurls a pulse every 20 s that only stone platforms shelter from. Thresholds use the
    /// scaled maximum, so a big group's phases land at the same fractions of the fight.
    fn boss_phases(&mut self, mi: usize, tick: u64) {
        let (hp, max, phase, enrage_at, bx, by, target, kind, phases) = {
            let m = &self.mobs[mi];
            (
                m.hp,
                m.max_hp,
                m.phase,
                m.enrage_at,
                m.x,
                m.y,
                m.target,
                m.kind,
                m.def.phases,
            )
        };
        let pct = hp * 100 / max.max(1);
        let (call, hot, rage) = if kind == content::MOB_SLAG_COLOSSUS {
            (
                "The Colossus roars. Slag Imps spill out of the crater walls!",
                "The crater glows white. Keep to the stone platforms!",
                "The Slag Colossus is enraged!",
            )
        } else {
            (
                "Dwadasa shrieks. Lattice Kunang pour out of the ring!",
                "The ring burns hotter. Finish it before it tears itself open!",
                "Dwadasa is enraged!",
            )
        };
        // The recipient list is built only on a real transition, not every tick.
        if phase == 0 && pct <= phases.0 {
            self.mobs[mi].phase = 1;
            let mut k = 0.0f32;
            for a in self.mobs.iter_mut().filter(|a| a.add) {
                a.hp = a.def.hp;
                a.x = bx + (k * 2.1).cos() * 5.0;
                a.y = by + (k * 2.1).sin() * 5.0;
                a.target = target;
                a.ledger.clear();
                k += 1.0;
            }
            let ids = self.ledger_ids(mi);
            self.warn_damagers(&ids, call);
        } else if phase == 1 && pct <= phases.1 {
            self.mobs[mi].phase = 2;
            self.mobs[mi].enrage_at = tick + BOSS_ENRAGE_TICKS;
            let ids = self.ledger_ids(mi);
            self.warn_damagers(&ids, hot);
        } else if phase == 2 && enrage_at != 0 && tick == enrage_at {
            let ids = self.ledger_ids(mi);
            self.warn_damagers(&ids, rage);
        }
        if self.mobs[mi].def.pit.is_some() {
            self.pit_pulse(mi, tick);
        }
    }

    fn pit_pulse(&mut self, mi: usize, tick: u64) {
        let Some(pit) = self.mobs[mi].def.pit else {
            return;
        };
        if self.mobs[mi].pulse_at == 0 {
            self.mobs[mi].pulse_at = tick + PULSE_EVERY_TICKS;
        }
        let (pulse_at, warned, bx, by, bid, kind) = {
            let m = &self.mobs[mi];
            (m.pulse_at, m.pulse_warned, m.x, m.y, m.id, m.kind)
        };
        let reach = pit.arena_radius + PULSE_REACH_SLACK;
        let near: Vec<usize> = (0..self.players.len())
            .filter(|&i| self.players[i].alive() && dist(self.players[i].x, self.players[i].y, bx, by) <= reach)
            .collect();
        if !warned && tick + PULSE_WARN_TICKS >= pulse_at {
            self.mobs[mi].pulse_warned = true;
            let text = if kind == content::MOB_SLAG_COLOSSUS {
                "The Colossus draws a breath of fire. Lava pulse in three: get onto a stone platform!"
            } else {
                "The ring scorches the air. Burn wave in three: get onto a stone platform!"
            };
            let cast = ServerMsg::MobCast {
                mob: bid,
                shape: 0,
                x: (bx * 100.0) as i16,
                y: (by * 100.0) as i16,
                radius: reach.round() as i16,
                ms: (PULSE_WARN_TICKS as u32 * 1000 / TICK_HZ as u32) as u16,
                seq: tick as u16,
            };
            for &i in &near {
                self.notice(i, 4, text);
                self.push(i, cast.clone());
            }
        }
        if tick >= pulse_at {
            self.mobs[mi].pulse_at = pulse_at + PULSE_EVERY_TICKS;
            self.mobs[mi].pulse_warned = false;
            for &i in &near {
                let (x, y) = (self.players[i].x, self.players[i].y);
                let safe = self
                    .zone
                    .safe_platforms
                    .iter()
                    .any(|&(px, py, r)| dist(x, y, px, py) <= r);
                if safe {
                    self.notice(i, 0, "The fire washes over the stone. You stand firm.");
                } else {
                    let dmg = self.players[i].max_hp() * 45 / 100;
                    self.damage_player(i, dmg, bid);
                }
            }
        }
    }

    /// The portal requests of this tick: (address, target zone id, x, y).
    pub fn take_transfers(&mut self) -> Vec<(SocketAddr, u8, f32, f32)> {
        std::mem::take(&mut self.transfers)
    }

    /// Takes a character out of this world for a move to another one. Nothing is saved or forgotten: the router keeps the address.
    pub fn detach(&mut self, addr: SocketAddr) -> Option<Player> {
        let i = *self.index.get(&addr)?;
        let id = self.players[i].id;
        self.party_leave(id);
        self.llm_pending.remove(&addr);
        let mut gone = self.players.swap_remove(i);
        self.index.remove(&gone.addr);
        self.by_id.remove(&gone.id);
        if i < self.players.len() {
            self.index.insert(self.players[i].addr, i);
            self.by_id.insert(self.players[i].id, i);
        }
        gone.channel = None;
        gone.talking = None;
        gone.dir = (0.0, 0.0);
        self.broadcast_name(gone.id, None);
        tracing::info!("player {} leaves {} through a portal", gone.id, self.zone.name);
        Some(gone)
    }

    /// Puts a character arriving through a portal into this world at (x, y), gives it a new id here and sends everything the
    /// client needs about the zone. Returns the Welcome, or gives the character back when the world is full (the router then returns it to where it came from).
    pub fn attach(&mut self, mut p: Player, x: f32, y: f32) -> Result<ServerMsg, Player> {
        if self.players.len() >= MAX_PLAYERS {
            return Err(p);
        }
        self.next_id += 1;
        let id = self.next_id;
        p.id = id;
        p.x = x.clamp(-MAP_HALF, MAP_HALF);
        p.y = y.clamp(-MAP_HALF, MAP_HALF);
        p.last_seen = self.tick;
        p.last_seq = 0;
        p.tokens = BUCKET_MAX;
        p.sent = (0, 0, 0, 0, 0, 0);
        p.keyframe_at = 0; // the client has never seen this zone: the next tick sends it whole
        p.portal_ticks = 0;
        p.portal_lock_until = self.tick + TICK_HZ * 4;
        let slot = self.players.len();
        self.index.insert(p.addr, slot);
        self.by_id.insert(id, slot);
        self.players.push(p);
        self.send_world_info(slot);
        self.send_name_list(slot);
        let arriving = self.players[slot].name.clone();
        self.broadcast_name(id, Some(&arriving));
        tracing::info!("player {id} arrives in {}", self.zone.name);
        Ok(ServerMsg::Welcome { id })
    }

    fn remove_at(&mut self, i: usize) {
        if self.players[i].token != 0 {
            let save = self.to_save(i);
            self.final_saves.push((self.players[i].token, save));
        }
        let id = self.players[i].id;
        self.party_leave(id);
        let gone = self.players.swap_remove(i);
        self.llm_pending.remove(&gone.addr);
        self.index.remove(&gone.addr);
        self.by_id.remove(&gone.id);
        if i < self.players.len() {
            self.index.insert(self.players[i].addr, i);
            self.by_id.insert(self.players[i].id, i);
        }
        self.evicted.push(gone.addr);
        self.broadcast_name(gone.id, None);
        tracing::info!("player {} removed (idle)", gone.id);
    }

    /// Ticks between snapshots for one client: 2 at 20 Hz means 10 updates a second, staggered by player id.
    pub const SNAPSHOT_TICKS: u64 = 2;

    /// Past this many players in one zone the per-client view build is the tick's own cost, so snapshots drop to
    /// `SNAPSHOT_TICKS + 1` (6.7 Hz). The client smooths toward each new position exponentially, so a slightly
    /// older frame reads as a little more lag, not a stutter. Measured in docs/architecture-scaling.md.
    pub const CROWDED_PLAYERS: usize = 400;

    /// Ticks between two snapshots for a zone holding `players` players. Kept as a free function of the count so
    /// the threshold can be tested without staging four hundred real clients.
    fn snapshot_stride(players: usize) -> u64 {
        if players >= Self::CROWDED_PLAYERS {
            Self::SNAPSHOT_TICKS + 1
        } else {
            Self::SNAPSHOT_TICKS
        }
    }

    /// Keyframe interval: one full snapshot every this many ticks (3 s at 20 Hz). It is what repairs whatever a
    /// dropped delta left the client believing, since UDP gives us no acknowledgement to retry from.
    pub const KEYFRAME_TICKS: u64 = 60;

    /// Interest-managed view: entities in the 3x3 cells around the player, nearest first, capped so the whole list
    /// always fits one packet. Fills `snap_p` / `snap_m`; the caller reads them and then hands the buffers back.
    fn build_view(&mut self, i: usize) {
        let (sx, sy) = (self.players[i].x, self.players[i].y);
        let me = self.players[i].id;
        let (cx, cy) = cell_of(sx, sy);
        self.cand_p.clear();
        self.cand_m.clear();
        for gy in cy.saturating_sub(1)..=(cy + 1).min(GRID_N - 1) {
            for gx in cx.saturating_sub(1)..=(cx + 1).min(GRID_N - 1) {
                let c = gy * GRID_N + gx;
                for &pi in &self.player_grid[c] {
                    // The grid only ever holds live indices (it is rebuilt after removals), so this cannot miss.
                    let p = &self.players[pi as usize];
                    let (dx, dy) = (p.x - sx, p.y - sy);
                    self.cand_p.push((dx * dx + dy * dy, pi));
                }
                for &mi in &self.mob_grid[c] {
                    let m = &self.mobs[mi as usize];
                    let (dx, dy) = (m.x - sx, m.y - sy);
                    self.cand_m.push((dx * dx + dy * dy, mi));
                }
            }
        }
        // Only the nearest few are sent: select them in O(n), then sort just those. Sorting the whole
        // neighbourhood made dense crowds (the 1000-bot benchmark, everyone spawns on one spot) the hot path.
        let nearest = |c: &mut Vec<(f32, u32)>, keep: usize| {
            // Ties break by id: with a crowd on one spot an arbitrary order would swap members every tick and the
            // delta stream would churn.
            let cmp = |a: &(f32, u32), b: &(f32, u32)| a.0.total_cmp(&b.0).then(a.1.cmp(&b.1));
            if c.len() > keep {
                c.select_nth_unstable_by(keep, cmp);
                c.truncate(keep);
            }
            c.sort_unstable_by(cmp);
        };
        nearest(&mut self.cand_p, VIEW_PLAYERS);
        nearest(&mut self.cand_m, VIEW_MOBS - VIEW_FX);
        let pstate = |p: &Player| PlayerState {
            id: p.id,
            x: p.x,
            y: p.y,
            hp: p.hp.min(u16::MAX as u32) as u16,
            max_hp: if p.view_max_hp == 0 { p.max_hp().min(u16::MAX as u32) as u16 } else { p.view_max_hp },
            level: p.level as u8,
            class: p.class as u8,
            look: p.look,
            app: p.app,
        };
        let mut players = std::mem::take(&mut self.snap_p);
        players.clear();
        players.extend(self.cand_p.iter().map(|&(_, pi)| pstate(&self.players[pi as usize])));
        if !players.iter().any(|p| p.id == me) {
            // joined this tick (not in grid yet): always tell the player about themselves
            players.insert(0, pstate(&self.players[i]));
            players.truncate(VIEW_PLAYERS);
        }
        let mut mobs = std::mem::take(&mut self.snap_m);
        mobs.clear();
        mobs.extend(self.cand_m.iter().map(|&(_, mi)| {
            let m = &self.mobs[mi as usize];
            MobState {
                id: m.id,
                x: m.x,
                y: m.y,
                hp: m.hp,
                max_hp: m.max_hp,
                kind: m.kind,
                state: packed_state(m),
            }
        }));
        // Turrets (kind 100) and ground zones (kind 101, max_hp = radius in decimeters) ride along as non-hostile entries.
        let mut specials = 0;
        for t in &self.turrets {
            if specials < VIEW_FX && dist(t.x, t.y, sx, sy) <= 45.0 {
                mobs.push(MobState {
                    id: t.id,
                    x: t.x,
                    y: t.y,
                    hp: 1,
                    max_hp: 1,
                    kind: KIND_TURRET,
                    state: 0,
                });
                specials += 1;
            }
        }
        for f in &self.fx {
            if specials < VIEW_FX && dist(f.x, f.y, sx, sy) <= 45.0 {
                mobs.push(MobState {
                    id: f.id,
                    x: f.x,
                    y: f.y,
                    hp: 1,
                    max_hp: (f.radius * 10.0) as u32,
                    kind: KIND_ZONE,
                    state: 0,
                });
                specials += 1;
            }
        }
        fit_snapshot(&mut players, &mut mobs);
        self.snap_p = players;
        self.snap_m = mobs;
    }

    /// A full snapshot of the view: the first message after a join, and every keyframe after that.
    pub fn snapshot_for(&mut self, i: usize) -> ServerMsg {
        self.build_view(i);
        // Sheen is not in the fixed player entry, so it rides beside the keyframe: only attuned characters send
        // anything, and a client that missed a one-off update is repaired here within a few seconds.
        let graded: Vec<usize> = self
            .snap_p
            .iter()
            .filter_map(|s| self.by_id.get(&s.id).copied())
            .filter(|&pi| self.players[pi].has_worn_grade())
            .collect();
        for target in graded {
            self.send_player_grades(i, target);
        }
        // Companions ride beside the keyframe too: a wisp that appeared while another player walked into view is
        // repaired here, and the common case (no spirit) sends nothing.
        let spirited: Vec<usize> = self
            .snap_p
            .iter()
            .filter_map(|s| self.by_id.get(&s.id).copied())
            .filter(|&pi| {
                self.players[pi]
                    .spirit
                    .is_some_and(|s| s.bound && s.bond > 0)
            })
            .collect();
        for target in spirited {
            let msg = self.spirit_aura_msg(target);
            self.push(i, msg);
        }
        ServerMsg::Snapshot {
            tick: self.tick,
            players: std::mem::take(&mut self.snap_p),
            mobs: std::mem::take(&mut self.snap_m),
        }
    }

    /// Only what changed since the last message this player was sent, or `None` when a tick has nothing to say.
    /// Entries are the full fixed-size records (not field-level deltas): a mob that walks re-sends 23 bytes, but
    /// nineteen players standing still send nothing at all.
    pub fn snapshot_delta_for(&mut self, i: usize) -> Option<ServerMsg> {
        self.build_view(i);
        let mut players = std::mem::take(&mut self.delta_p);
        let mut mobs = std::mem::take(&mut self.delta_m);
        let mut gone = std::mem::take(&mut self.delta_gone);
        let mut vis = std::mem::take(&mut self.vis_ids);
        players.clear();
        mobs.clear();
        gone.clear();
        vis.clear();
        vis.extend(self.snap_p.iter().map(|s| s.id));
        vis.extend(self.snap_m.iter().map(|s| s.id));
        // Positions go out as whole centimetres; everything else is only sent when it actually changed.
        let q = |v: f32| (v * 100.0).round().clamp(i16::MIN as f32, i16::MAX as f32) as i16;
        {
            let p = &mut self.players[i];
            for s in &self.snap_p {
                let prev = p.seen_p.iter().find(|pv| pv.id == s.id);
                let changed = prev
                    .is_none_or(|pv| q(pv.x) != q(s.x) || q(pv.y) != q(s.y) || pv.hp != s.hp);
                let rest_same = prev.is_some_and(|pv| {
                    pv.max_hp == s.max_hp && pv.level == s.level && pv.class == s.class && pv.look == s.look && pv.app == s.app
                });
                if !changed && rest_same {
                    continue;
                }
                players.push(PlayerDelta {
                    id: s.id,
                    x: q(s.x),
                    y: q(s.y),
                    hp: s.hp,
                    rest: if rest_same {
                        None
                    } else {
                        Some(PlayerRest { max_hp: s.max_hp, level: s.level, class: s.class, look: s.look, app: s.app })
                    },
                });
                match p.seen_p.iter_mut().find(|pv| pv.id == s.id) {
                    Some(slot) => *slot = s.clone(),
                    None => p.seen_p.push(s.clone()),
                };
            }
            for s in &self.snap_m {
                let prev = p.seen_m.iter().find(|pv| pv.id == s.id);
                let changed = prev
                    .is_none_or(|pv| q(pv.x) != q(s.x) || q(pv.y) != q(s.y) || pv.hp != s.hp);
                let rest_same = prev
                    .is_some_and(|pv| pv.max_hp == s.max_hp && pv.kind == s.kind && pv.state == s.state);
                if !changed && rest_same {
                    continue;
                }
                mobs.push(MobDelta {
                    id: s.id,
                    x: q(s.x),
                    y: q(s.y),
                    hp: s.hp,
                    rest: if rest_same {
                        None
                    } else {
                        Some(MobRest { max_hp: s.max_hp, kind: s.kind, state: s.state })
                    },
                });
                match p.seen_m.iter_mut().find(|pv| pv.id == s.id) {
                    Some(slot) => *slot = s.clone(),
                    None => p.seen_m.push(s.clone()),
                };
            }
            // Anything the client still holds that fell out of the view (or died) is named, so it can be forgotten.
            p.seen_p.retain(|sv| {
                let keep = vis.contains(&sv.id);
                if !keep {
                    gone.push(sv.id);
                }
                keep
            });
            p.seen_m.retain(|sv| {
                let keep = vis.contains(&sv.id);
                if !keep {
                    gone.push(sv.id);
                }
                keep
            });
        }
        self.vis_ids = vis;
        if players.is_empty() && mobs.is_empty() && gone.is_empty() {
            // Nothing changed anywhere in view: no datagram at all. Recycling keeps the steady state allocation-free.
            self.delta_p = players;
            self.delta_m = mobs;
            self.delta_gone = gone;
            return None;
        }
        Some(ServerMsg::SnapshotDelta {
            tick: self.tick,
            players,
            mobs,
            gone,
        })
    }

    pub fn for_each_snapshot(&mut self, mut f: impl FnMut(SocketAddr, &ServerMsg)) {
        // Update-rate LOD: 10 Hz per client, with clients spread over the stride so the work lands on
        // different ticks. A crowded zone drops to 6.7 Hz rather than blow the tick budget.
        let stride = Self::snapshot_stride(self.players.len());
        for i in 0..self.players.len() {
            if (self.tick + self.players[i].id as u64) % stride != 0 {
                continue;
            }
            let t = std::time::Instant::now();
            let keyframe = self.players[i].keyframe_at <= self.tick;
            let msg = if keyframe {
                self.players[i].keyframe_at = self.tick + Self::KEYFRAME_TICKS;
                Some(self.snapshot_for(i))
            } else {
                self.snapshot_delta_for(i)
            };
            self.snap_build += t.elapsed();
            let Some(msg) = msg else { continue };
            // A keyframe is the new baseline for the deltas that follow it.
            if let ServerMsg::Snapshot { players, mobs, .. } = &msg {
                let p = &mut self.players[i];
                p.seen_p.clear();
                p.seen_p.extend(players.iter().cloned());
                p.seen_m.clear();
                p.seen_m.extend(mobs.iter().cloned());
            }
            f(self.players[i].addr, &msg);
            // hand the buffers back for the next tick: no allocation in steady state
            match msg {
                ServerMsg::Snapshot { mut players, mut mobs, .. } => {
                    players.clear();
                    mobs.clear();
                    self.snap_p = players;
                    self.snap_m = mobs;
                }
                ServerMsg::SnapshotDelta { mut players, mut mobs, mut gone, .. } => {
                    players.clear();
                    mobs.clear();
                    gone.clear();
                    self.delta_p = players;
                    self.delta_m = mobs;
                    self.delta_gone = gone;
                }
                _ => {}
            }
        }
    }

    pub fn take_outbox(&mut self) -> Vec<(SocketAddr, ServerMsg)> {
        std::mem::take(&mut self.outbox)
    }

    /// Addresses removed since the last call (idle eviction), so the router can forget them.
    pub fn take_evicted(&mut self) -> Vec<SocketAddr> {
        std::mem::take(&mut self.evicted)
    }

    pub fn player_count(&self) -> usize {
        self.players.len()
    }

    /// True when this zone still holds the live body for `token`: a reconnecting client belongs to that zone, not to
    /// the zone of its race (a character that walked through a portal must come back where it was).
    pub fn has_token(&self, token: u64) -> bool {
        token != 0 && self.players.iter().any(|p| p.token == token)
    }

    #[cfg(test)]
    pub fn journal(&self) -> Vec<ledger::Entry> {
        self.ledger.journal()
    }
}

/// How a skill is aimed, for the client: 0 none, 1 hostile target, 2 friendly target.
fn target_rule(kind: Kind) -> u8 {
    match kind {
        Kind::SingleDamage
        | Kind::LineDamage
        | Kind::DashStrike
        | Kind::ConeDamage
        | Kind::GroundZone
        | Kind::Tether => 1,
        Kind::Repair | Kind::Link => 2,
        _ => 0,
    }
}

fn ms_ticks(ms: u32) -> u64 {
    (ms as u64 * TICK_HZ).div_ceil(1000)
}

fn strings(lines: &[&str]) -> Vec<String> {
    lines.iter().map(|s| s.to_string()).collect()
}

fn reward_text(d: &content::story::QuestDef) -> String {
    let item = story::item(d.reward_item).map(|i| i.name).unwrap_or("-");
    format!("Reward: {item}, {} XP", d.xp)
}

fn quest_log(q: &QuestState, target: Option<(f32, f32, f32)>) -> ServerMsg {
    let def = quest::def_of(q).expect("active quest exists");
    let step = quest::current(q).expect("quest has a current step");
    let goal = step.step.goal();
    let (text, progress, status) = if q.ready {
        let to = story::npc(def.turn_in)
            .map(|n| n.name)
            .unwrap_or("the giver");
        (format!("Return to {to}"), goal, 1)
    } else {
        (step.text.to_string(), q.progress, 0)
    };
    let (x, y, radius) = target.unwrap_or((0.0, 0.0, 0.0));
    ServerMsg::QuestLog {
        quest: def.id,
        title: def.name.into(),
        text,
        progress,
        goal,
        status,
        x,
        y,
        radius,
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use protocol::{encode, MAX_PACKET};

    fn addr_n(n: u16) -> SocketAddr {
        format!("127.0.0.1:{}", 40000 + n).parse().unwrap()
    }
    fn addr() -> SocketAddr {
        addr_n(0)
    }
    fn hello(class: u16) -> ClientMsg {
        ClientMsg::Hello {
            name: "t".into(),
            class,
            token: 0,
            app: [0; 7],
        }
    }
    fn joined() -> World {
        let mut w = World::default();
        w.handle(addr(), hello(1));
        w.take_outbox();
        w
    }
    fn tick_n(w: &mut World, n: u64) {
        for _ in 0..n {
            w.tick();
            // keep the single test client alive and unthrottled
            for p in &mut w.players {
                p.last_seen = w.tick;
            }
        }
    }
    fn me(w: &World) -> &Player {
        &w.players[0]
    }
    fn msgs(w: &mut World) -> Vec<ServerMsg> {
        w.take_outbox().into_iter().map(|(_, m)| m).collect()
    }
    fn teleport(w: &mut World, x: f32, y: f32) {
        w.players[0].x = x;
        w.players[0].y = y;
    }
    fn send(w: &mut World, seq: &mut u32, f: impl FnOnce(u32) -> ClientMsg) {
        *seq += 1;
        w.handle(addr(), f(*seq));
    }
    fn mob_idx(w: &World, kind: u16) -> usize {
        w.mobs
            .iter()
            .position(|m| m.kind == kind && !m.add)
            .unwrap()
    }

    #[test]
    fn speed_hack_vector_is_clamped() {
        let mut w = joined();
        w.handle(
            addr(),
            ClientMsg::Input {
                seq: 1,
                dir_x: 1000.0,
                dir_y: 0.0,
            },
        );
        let x0 = me(&w).x;
        tick_n(&mut w, 20);
        let moved = me(&w).x - x0;
        assert!((moved - SPEED).abs() < 0.2, "moved {moved} in 1s");
    }

    #[test]
    fn gm_mode_scales_speed_and_xp_only_when_set() {
        // A verification bot should spend its run on quest steps, not on the walk or the level gates.
        let mut w = joined();
        assert_eq!(w.gm_speed, 1.0, "test mode is off unless asked for");
        assert_eq!(w.gm_xp, 1, "test mode is off unless asked for");
        w.gm_speed = 2.0;
        w.gm_xp = 10;
        w.handle(
            addr(),
            ClientMsg::Input {
                seq: 1,
                dir_x: 1.0,
                dir_y: 0.0,
            },
        );
        let x0 = me(&w).x;
        tick_n(&mut w, 20);
        let moved = me(&w).x - x0;
        assert!((moved - SPEED * 2.0).abs() < 0.4, "moved {moved} in 1s at x2 speed");
        let before = me(&w).xp;
        w.add_xp(0, 5);
        assert_eq!(me(&w).xp - before, 50, "xp award was not multiplied");
    }

    #[test]
    fn names_are_trimmed_and_announced_to_the_zone() {
        let mut w = World::default();
        w.handle(
            addr(),
            ClientMsg::Hello {
                name: "  Raka\u{7}  ".into(),
                class: 1,
                token: 0,
                app: [0; 7],
            },
        );
        tick_n(&mut w, 1); // name deltas go out with the tick, one message per player
        let announced: Vec<(bool, Vec<(u32, String)>)> = msgs(&mut w)
            .into_iter()
            .filter_map(|m| match m {
                ServerMsg::PlayerNames { full, names, .. } => Some((full, names)),
                _ => None,
            })
            .collect();
        // full list first (for the newcomer), then the one-entry announcement to the zone
        assert_eq!(announced[0], (true, vec![(1, "Raka".to_string())]));
        assert_eq!(announced[1], (false, vec![(1, "Raka".to_string())]));
        // a second character (empty name) joins: the newcomer gets the whole list, the zone just the new entry
        w.handle(
            addr_n(1),
            ClientMsg::Hello {
                name: "   ".into(),
                class: 2,
                token: 0,
                app: [0; 7],
            },
        );
        tick_n(&mut w, 1);
        let (mut full, mut deltas) = (Vec::new(), Vec::new());
        for (a, m) in w.take_outbox() {
            if let ServerMsg::PlayerNames { full: f, names, .. } = m {
                if f {
                    full = names;
                } else {
                    deltas.push((a, names));
                }
            }
        }
        assert_eq!(full.len(), 2);
        assert!(full.iter().any(|(_, n)| n == "Sailor"));
        assert!(deltas
            .iter()
            .any(|(a, n)| *a == addr() && n == &vec![(2, "Sailor".to_string())]));
    }

    #[test]
    fn a_join_storm_is_batched_not_one_broadcast_per_join() {
        let mut w = World::default();
        for i in 0..HELLOS_PER_TICK as u16 {
            w.handle(
                addr_n(i),
                ClientMsg::Hello {
                    name: "n".into(),
                    class: 1,
                    token: 0,
                    app: [0; 7],
                },
            );
        }
        // joins send the newcomer their full list at once, but no delta is broadcast until the tick
        for (_, m) in w.take_outbox() {
            assert!(!matches!(m, ServerMsg::PlayerNames { full: false, .. }));
        }
        tick_n(&mut w, 1);
        let (mut delta, mut messages) = (Vec::new(), 0);
        for (a, m) in w.take_outbox() {
            if a != addr_n(0) {
                continue;
            }
            assert!(encode(&m).len() <= MAX_PACKET, "a batched name message overflows");
            if let ServerMsg::PlayerNames { full: false, names, .. } = m {
                messages += 1;
                delta.extend(names);
            }
        }
        // 50 events at 40 per chunk is 2 datagrams, not 50 packets
        assert_eq!(messages, 2, "a burst of joins is batched into chunks");
        assert_eq!(delta.len(), HELLOS_PER_TICK as usize);
    }

    #[test]
    fn a_reconnecting_token_takes_over_its_live_body() {
        let mut w = World::default();
        let hello = |token| ClientMsg::Hello {
            name: "Raka".into(),
            class: 1,
            token,
            app: [0; 7],
        };
        assert!(matches!(w.handle(addr(), hello(9)), Some(ServerMsg::Welcome { id: 1 })));
        // same character, new socket: the reply is a Welcome with the same id
        assert!(matches!(w.handle(addr_n(1), hello(9)), Some(ServerMsg::Welcome { id: 1 })));
        assert_eq!(w.player_count(), 1, "no second body");
        assert!(w.admit(addr()).is_none(), "the stale socket is forgotten");
        assert!(w.admit(addr_n(1)).is_some());
    }

    #[test]
    fn name_list_is_chunked_into_single_datagrams() {
        let mut w = World::default();
        for i in 0..300u16 {
            // joins are flood-guarded per tick: let the budget refill between batches of 50
            if i % 50 == 49 {
                tick_n(&mut w, 1);
            }
            w.handle(
                addr_n(i),
                ClientMsg::Hello {
                    name: format!("Sailor{i:02}"),
                    class: 1,
                    token: 0,
                    app: [0; 7],
                },
            );
        }
        w.take_outbox();
        let newcomer = addr_n(300);
        w.handle(
            newcomer,
            ClientMsg::Hello {
                name: "Late".into(),
                class: 1,
                token: 0,
                app: [0; 7],
            },
        );
        let mut chunks = Vec::new();
        for (a, m) in w.take_outbox() {
            let len = encode(&m).len();
            assert!(len <= MAX_PACKET, "a message to {a} is {len} bytes");
            if a == newcomer {
                if let ServerMsg::PlayerNames { full: true, chunk, last, names } = m {
                    chunks.push((chunk, last, names.len()));
                }
            }
        }
        let total: usize = chunks.iter().map(|(_, _, n)| n).sum();
        assert_eq!(total, 301, "every character is in the newcomer's list");
        assert!(chunks.len() > 1, "300+ names do not fit one datagram");
        assert!(chunks.last().unwrap().1, "the list ends with a last chunk");
    }

    #[test]
    fn chat_reaches_the_zone_cleaned_and_rate_limited() {
        let mut w = World::default();
        w.handle(
            addr(),
            ClientMsg::Hello {
                name: "Raka".into(),
                class: 1,
                token: 0,
                app: [0; 7],
            },
        );
        w.handle(
            addr_n(1),
            ClientMsg::Hello {
                name: "Sari".into(),
                class: 2,
                token: 0,
                app: [0; 7],
            },
        );
        w.take_outbox();
        w.handle(
            addr(),
            ClientMsg::Chat {
                seq: 1,
                text: "  halo\u{7}\u{1}  ".into(),
            },
        );
        let heard = w.take_outbox();
        assert_eq!(heard.len(), 2, "the whole zone hears it, the speaker included");
        for (_, m) in &heard {
            match m {
                ServerMsg::Chat { from, name, text } => {
                    assert_eq!((*from, name.as_str(), text.as_str()), (1, "Raka", "halo"));
                }
                other => panic!("unexpected {other:?}"),
            }
        }
        // speaking again inside the second is dropped; empty text never leaves the client
        w.handle(
            addr(),
            ClientMsg::Chat {
                seq: 2,
                text: "again".into(),
            },
        );
        assert!(w.take_outbox().is_empty());
        for _ in 0..CHAT_COOLDOWN_TICKS {
            w.tick();
        }
        w.take_outbox();
        w.handle(
            addr(),
            ClientMsg::Chat {
                seq: 3,
                text: "   ".into(),
            },
        );
        assert!(w.take_outbox().is_empty(), "empty text is not broadcast");
        w.handle(
            addr(),
            ClientMsg::Chat {
                seq: 4,
                text: "lagi".into(),
            },
        );
        assert_eq!(w.take_outbox().len(), 2);
    }

    #[test]
    fn replayed_nan_and_unknown_inputs_rejected() {
        let mut w = joined();
        w.handle(
            addr(),
            ClientMsg::Input {
                seq: 5,
                dir_x: 1.0,
                dir_y: 0.0,
            },
        );
        w.handle(
            addr(),
            ClientMsg::Input {
                seq: 5,
                dir_x: -1.0,
                dir_y: 0.0,
            },
        );
        assert_eq!(me(&w).dir, (1.0, 0.0));
        w.handle(
            addr(),
            ClientMsg::Input {
                seq: 6,
                dir_x: f32::NAN,
                dir_y: 0.0,
            },
        );
        assert_eq!(me(&w).dir, (1.0, 0.0));
        assert!(w
            .handle(
                addr_n(9),
                ClientMsg::Input {
                    seq: 1,
                    dir_x: 1.0,
                    dir_y: 0.0
                }
            )
            .is_none());
    }

    #[test]
    fn joining_sends_world_info_and_welcome() {
        let mut w = World::default();
        assert!(matches!(
            w.handle(addr(), hello(1)),
            Some(ServerMsg::Welcome { id: 1 })
        ));
        let m = msgs(&mut w);
        assert!(m.iter().any(|m| matches!(m, ServerMsg::Zone { .. })));
        assert!(m.iter().any(|m| matches!(m, ServerMsg::Npcs { .. })));
        assert!(m.iter().any(|m| matches!(m, ServerMsg::Skills { skills } if skills.iter().any(|s| s.id == 201) && skills.iter().any(|s| s.id == 900))));
        assert!(
            w.handle(addr_n(1), hello(99)).is_none(),
            "unknown class gets no character"
        );
    }

    #[test]
    fn dialogue_offer_accept_and_wrong_quest_rejected() {
        let mut w = joined();
        let mut s = 0;
        send(&mut w, &mut s, |q| ClientMsg::Interact {
            seq: q,
            target: NPC_BASE + story::NPC_ADHISTI as u32,
        });
        let m = msgs(&mut w);
        assert!(m.iter().any(|m| matches!(
            m,
            ServerMsg::Dialogue {
                action: 1,
                quest: 1001,
                ..
            }
        )));
        send(&mut w, &mut s, |q| ClientMsg::Accept {
            seq: q,
            quest: 1002,
        }); // not on offer
        assert!(me(&w).active.is_empty());
        send(&mut w, &mut s, |q| ClientMsg::Accept {
            seq: q,
            quest: 1001,
        });
        assert_eq!(me(&w).active.len(), 1);
        let m = msgs(&mut w);
        assert!(m.iter().any(|m| matches!(
            m,
            ServerMsg::QuestLog {
                quest: 1001,
                status: 0,
                goal: 5,
                ..
            }
        )));
    }

    #[test]
    fn talking_from_far_away_is_refused() {
        let mut w = joined();
        teleport(&mut w, 50.0, 50.0);
        let mut s = 0;
        send(&mut w, &mut s, |q| ClientMsg::Interact {
            seq: q,
            target: NPC_BASE + story::NPC_ADHISTI as u32,
        });
        assert!(!msgs(&mut w)
            .iter()
            .any(|m| matches!(m, ServerMsg::Dialogue { .. })));
    }

    #[test]
    fn asking_an_npc_answers_with_speech_in_range_only() {
        let mut w = joined();
        let mut s = 0;
        teleport(&mut w, 5.0, 6.0); // in front of Nyai Sarimah
        send(&mut w, &mut s, |q| ClientMsg::Ask {
            seq: q,
            npc: NPC_BASE + story::NPC_SARIMAH as u32,
            text: "Who are you?".into(),
        });
        assert!(msgs(&mut w).iter().any(|m| matches!(
            m,
            ServerMsg::Speech { npc, speaker, text, secs, voice }
                if *npc == NPC_BASE + story::NPC_SARIMAH as u32
                    && speaker == "Nyai Sarimah"
                    && text.contains("Nyai Sarimah")
                    && *secs > 0.0
                    && voice.is_empty()
        )));
        // Out of reach: no model call, no line back.
        teleport(&mut w, 60.0, 60.0);
        w.players[0].chat_next = 0; // ignore the one-a-second allowance for this check
        send(&mut w, &mut s, |q| ClientMsg::Ask {
            seq: q,
            npc: NPC_BASE + story::NPC_SARIMAH as u32,
            text: "Hello?".into(),
        });
        assert!(!msgs(&mut w)
            .iter()
            .any(|m| matches!(m, ServerMsg::Speech { .. })));
    }

    #[test]
    fn first_quest_full_loop_pays_item_xp_flag_and_ledger() {
        let mut w = joined();
        let mut s = 0;
        send(&mut w, &mut s, |q| ClientMsg::Interact {
            seq: q,
            target: NPC_BASE + story::NPC_ADHISTI as u32,
        });
        send(&mut w, &mut s, |q| ClientMsg::Accept {
            seq: q,
            quest: 1001,
        });
        for _ in 0..5 {
            let mi = mob_idx(&w, content::MOB_LAGOON_SKITTER);
            let kill = w
                .mobs
                .iter()
                .position(|m| m.kind == content::MOB_LAGOON_SKITTER && m.hp > 0)
                .unwrap_or(mi);
            w.mobs[kill].x = me(&w).x + 1.0;
            w.mobs[kill].y = me(&w).y;
            w.hit_mob(0, kill, 10_000);
        }
        assert!(me(&w).active[0].ready);
        send(&mut w, &mut s, |q| ClientMsg::TurnIn {
            seq: q,
            quest: 1001,
        });
        assert!(me(&w).active.is_empty() && me(&w).done == vec![1001]);
        assert!(me(&w).flags.contains(&"rising_water_done"));
        assert!(me(&w)
            .items
            .iter()
            .any(|s| s.id == story::ITEM_RAIL_CARBINE));
        assert!(w.journal().len() >= 1, "reward minted through the ledger");
        assert!(me(&w).level >= 2, "100 quest xp + kills reach level 2");
    }

    #[test]
    fn cannot_turn_in_before_ready_or_twice() {
        let mut w = joined();
        let mut s = 0;
        send(&mut w, &mut s, |q| ClientMsg::Interact {
            seq: q,
            target: NPC_BASE + story::NPC_ADHISTI as u32,
        });
        send(&mut w, &mut s, |q| ClientMsg::Accept {
            seq: q,
            quest: 1001,
        });
        send(&mut w, &mut s, |q| ClientMsg::TurnIn {
            seq: q,
            quest: 1001,
        });
        assert!(
            me(&w).done.is_empty() && me(&w).items.is_empty(),
            "not ready"
        );
    }

    #[test]
    fn mob_aggros_chases_hurts_and_player_respawns_at_the_gate() {
        let mut w = joined();
        let mi = mob_idx(&w, content::MOB_LAGOON_SKITTER);
        let (mx, my) = (w.mobs[mi].x, w.mobs[mi].y);
        teleport(&mut w, mx + 5.0, my);
        let hp0 = me(&w).hp;
        tick_n(&mut w, 100);
        assert!(w.mobs[mi].target.is_some(), "mob noticed the player");
        assert!(me(&w).hp < hp0, "the Yuyu bit us");
        // Make the player very fragile and keep the mob on them: they must die and respawn.
        w.players[0].hp = 1;
        tick_n(&mut w, 60);
        assert!(
            !me(&w).alive() || me(&w).hp == me(&w).max_hp(),
            "died or already respawned"
        );
        tick_n(&mut w, RESPAWN_TICKS + 5);
        assert!(me(&w).alive());
        assert_eq!(me(&w).hp, me(&w).max_hp());
        assert!(
            dist(me(&w).x, me(&w).y, w.zone.spawn.0, w.zone.spawn.1) < 1.0,
            "respawned at the Gate"
        );
    }

    #[test]
    fn mob_gives_up_past_its_leash_and_heals_at_home() {
        let mut w = joined();
        let mi = mob_idx(&w, content::MOB_LAGOON_SKITTER);
        let (hx, hy) = w.mobs[mi].home;
        teleport(&mut w, hx + 3.0, hy);
        w.mobs[mi].hp = 10;
        w.mobs[mi].target = Some(me(&w).id);
        teleport(&mut w, hx + 90.0, hy); // far beyond the leash
        tick_n(&mut w, 400);
        assert!(w.mobs[mi].target.is_none());
        assert_eq!(
            w.mobs[mi].hp, w.mobs[mi].def.hp,
            "healed after returning home"
        );
    }

    #[test]
    fn cast_rules_range_cooldown_resource_and_level_gate() {
        let mut w = joined();
        let mut s = 0;
        let mi = mob_idx(&w, content::MOB_LAGOON_SKITTER);
        let id = w.mobs[mi].id;
        let (mx, my) = (w.mobs[mi].x, w.mobs[mi].y);
        teleport(&mut w, mx + 40.0, my);
        send(&mut w, &mut s, |q| ClientMsg::Cast {
            seq: q,
            skill: 201,
            target: id,
        });
        assert_eq!(
            w.mobs[mi].hp, w.mobs[mi].def.hp,
            "out of range: nothing happens"
        );
        teleport(&mut w, mx + 4.0, my);
        send(&mut w, &mut s, |q| ClientMsg::Cast {
            seq: q,
            skill: 201,
            target: id,
        });
        let after_first = w.mobs[mi].hp;
        assert!(after_first < w.mobs[mi].def.hp);
        send(&mut w, &mut s, |q| ClientMsg::Cast {
            seq: q,
            skill: 201,
            target: id,
        });
        assert_eq!(
            w.mobs[mi].hp, after_first,
            "cooldown blocks the second cast"
        );
        assert_eq!(me(&w).resource, content::RESOURCE_MAX - 10);
        send(&mut w, &mut s, |q| ClientMsg::Cast {
            seq: q,
            skill: 101,
            target: id,
        }); // another basic job's skill
        assert_eq!(w.mobs[mi].hp, after_first);
    }

    #[test]
    fn overclock_buffs_then_bills_charge() {
        let mut w = joined();
        w.players[0].level = 30;
        w.players[0].job_tier = 2;
        let mut s = 0;
        send(&mut w, &mut s, |q| ClientMsg::Cast {
            seq: q,
            skill: 1007,
            target: 0,
        });
        assert!(me(&w).overclock_until > w.tick);
        tick_n(&mut w, OVERCLOCK_TICKS + 2);
        assert_eq!(me(&w).penalty_casts, 3);
    }

    #[test]
    fn piercing_beam_hits_several_mobs_in_a_line() {
        let mut w = joined();
        w.players[0].level = 8;
        let ids: Vec<usize> = (0..3).collect();
        for (k, &mi) in ids.iter().enumerate() {
            w.mobs[mi].x = 10.0 + 4.0 * k as f32;
            w.mobs[mi].y = 2.0;
        }
        teleport(&mut w, 1.0, 2.0);
        let mut s = 0;
        let target = w.mobs[ids[2]].id;
        send(&mut w, &mut s, |q| ClientMsg::Cast {
            seq: q,
            skill: 202,
            target,
        });
        for &mi in &ids {
            assert!(
                w.mobs[mi].hp < w.mobs[mi].def.hp,
                "mob {mi} was in the beam"
            );
        }
    }

    #[test]
    fn jamu_heals_once_per_cooldown() {
        let mut w = joined();
        w.players[0].hp = 10;
        let mut s = 0;
        send(&mut w, &mut s, |q| ClientMsg::Cast {
            seq: q,
            skill: content::SKILL_JAMU,
            target: 0,
        });
        let healed = me(&w).hp;
        assert!(healed > 40);
        w.players[0].hp = 10;
        send(&mut w, &mut s, |q| ClientMsg::Cast {
            seq: q,
            skill: content::SKILL_JAMU,
            target: 0,
        });
        assert_eq!(me(&w).hp, 10, "cooldown");
    }

    #[test]
    fn xp_levels_up_heals_and_stops_at_cap() {
        let mut w = joined();
        w.add_xp(0, 100);
        assert_eq!(me(&w).level, 2);
        w.add_xp(0, 1_000_000);
        assert_eq!(me(&w).level, story::MAX_LEVEL);
        assert_eq!(me(&w).hp, me(&w).max_hp());
    }

    #[test]
    fn overlevelled_players_earn_less_xp() {
        let mut w = joined();
        w.add_xp(0, 1_500);
        let before = me(&w).xp;
        w.grant_xp(0, 100, 1);
        assert!(me(&w).xp - before < 100);
    }

    fn give(w: &mut World, id: u32) {
        let pi = 0;
        w.players[pi].push_item(id, 1, 0);
    }

    fn eq_id(family: u8, kind: usize) -> u32 {
        gear::item_id(family, kind)
    }

    #[test]
    fn bonuses_come_only_from_worn_gear() {
        let mut w = joined();
        w.players[0].level = 12;
        let (hp0, wd0, def0) = (me(&w).max_hp(), me(&w).weapon_damage(), me(&w).defense());
        give(&mut w, eq_id(5, 1)); // Majapahit Golden Kawaca, carried but not worn
        assert_eq!(
            (me(&w).max_hp(), me(&w).weapon_damage(), me(&w).defense()),
            (hp0, wd0, def0),
            "carrying is not wearing"
        );
        w.equip(0, eq_id(5, 1), false);
        assert!(me(&w).max_hp() > hp0 && me(&w).defense() > def0);
        give(&mut w, eq_id(5, 8)); // weapon (knife), needs mastery 7 at this level
        w.equip(0, eq_id(5, 8), false);
        assert_eq!(
            me(&w).equipment[gear::SLOT_WEAPON as usize],
            0,
            "not trained: refused"
        );
        w.players[0].mastery = [10_000; gear::WT_COUNT];
        w.equip(0, eq_id(5, 8), false);
        assert!(me(&w).weapon_damage() > wd0);
        w.unequip(0, gear::SLOT_UPPER);
        assert_eq!(me(&w).defense(), 0);
    }

    #[test]
    fn kingdom_sets_pay_at_two_three_and_five_pieces() {
        let mut w = joined();
        w.players[0].level = 12;
        for kind in [0usize, 1, 2, 3, 4] {
            give(&mut w, eq_id(5, kind)); // Majapahit, the joined character's people
        }
        let level = me(&w).level;
        w.equip(0, eq_id(5, 1), false); // upper alone
        assert_eq!(me(&w).set_pcts(), (0, 0, 0), "one piece is not a set");

        w.equip(0, eq_id(5, 2), false); // lower: two pieces
        assert_eq!(me(&w).set_pcts(), (5, 0, 0));
        let raw_hp = content::BASE_HP
            + content::HP_PER_LEVEL * (level - 1)
            + me(&w).worn().map(|(d, _)| d.bonus_max_hp).sum::<u32>();
        assert_eq!(me(&w).max_hp(), raw_hp * 105 / 100, "two pieces: +5% HP");
        assert!(msgs(&mut w)
            .iter()
            .any(|m| matches!(m, ServerMsg::SetBonus { pieces: 2, hp_pct: 5, .. })));

        w.equip(0, eq_id(5, 0), false); // head: three pieces
        assert_eq!(me(&w).set_pcts(), (5, 5, 0));

        w.equip(0, eq_id(5, 3), false);
        w.equip(0, eq_id(5, 4), false); // five pieces
        assert_eq!(me(&w).set_pcts(), (8, 8, 8));
        let raw_def: u32 = me(&w).worn().map(|(d, _)| d.defense).sum();
        assert_eq!(me(&w).defense(), raw_def * 108 / 100, "five pieces: +8% DEF");
        assert!(msgs(&mut w)
            .iter()
            .any(|m| matches!(m, ServerMsg::SetBonus { pieces: 5, hp_pct: 8, def_pct: 8, .. })));
    }

    #[test]
    fn set_bonus_clears_when_a_piece_comes_off() {
        let mut w = joined();
        w.players[0].level = 12;
        for kind in [1usize, 2] {
            give(&mut w, eq_id(5, kind));
            w.equip(0, eq_id(5, kind), false);
        }
        assert_eq!(me(&w).set_pcts(), (5, 0, 0));
        w.unequip(0, gear::SLOT_LOWER);
        assert_eq!(me(&w).set_pcts(), (0, 0, 0), "back below the first step");
        assert!(msgs(&mut w)
            .iter()
            .any(|m| matches!(m, ServerMsg::SetBonus { pieces: 0, .. })));
    }

    #[test]
    fn equip_enforces_level_class_slot_and_ownership() {
        let mut w = joined(); // Lattice Gunner, level 1
        let not_owned = eq_id(1, 0);
        w.equip(0, not_owned, false);
        assert_eq!(me(&w).equipment[0], 0, "must own it");
        give(&mut w, eq_id(5, 0)); // Majapahit helm: level 11
        w.equip(0, eq_id(5, 0), false);
        assert_eq!(me(&w).equipment[0], 0, "level gate");
        give(&mut w, eq_id(4, 0)); // Gowa coif: Garudhar only
        w.players[0].level = 12;
        w.equip(0, eq_id(4, 0), false);
        assert_eq!(me(&w).equipment[0], 0, "wrong race");
        w.equip(0, eq_id(5, 0), false);
        assert_eq!(me(&w).equipment[0], eq_id(5, 0));
        give(&mut w, eq_id(5, 5)); // Surya shield: Aegis Warden only among Atlanteans
        w.equip(0, eq_id(5, 5), false);
        assert_eq!(me(&w).equipment[6], 0, "a Lattice Gunner carries no shield");
    }

    #[test]
    fn bag_stacks_swap_their_places_and_the_client_hears_about_it() {
        let mut w = joined();
        give(&mut w, eq_id(5, 0));
        give(&mut w, eq_id(5, 1));
        let before: Vec<(u32, u32, u8)> =
            me(&w).items.iter().map(|s| (s.id, s.count, s.grade)).collect();
        assert!(before.len() >= 2);
        w.take_outbox();
        let mut s = 0;
        send(&mut w, &mut s, |q| ClientMsg::MoveItem {
            seq: q,
            from: 0,
            to: 1,
        });
        let after: Vec<(u32, u32, u8)> =
            me(&w).items.iter().map(|s| (s.id, s.count, s.grade)).collect();
        let mut want = before.clone();
        want.swap(0, 1);
        assert_eq!(after, want, "exactly the two named stacks trade places");
        let m = msgs(&mut w);
        assert!(m.iter().any(|m| matches!(m, ServerMsg::Inventory { last: true, .. })));
        assert!(m.iter().any(|m| matches!(m, ServerMsg::Grades { .. })));

        // A stale index and a self-drop change nothing.
        let frozen = me(&w).items.clone();
        send(&mut w, &mut s, |q| ClientMsg::MoveItem {
            seq: q,
            from: 0,
            to: 99,
        });
        send(&mut w, &mut s, |q| ClientMsg::MoveItem {
            seq: q,
            from: 2,
            to: 2,
        });
        assert_eq!(me(&w).items, frozen);
    }

    #[test]
    fn warriors_carry_shields_and_rings_fill_both_slots() {
        let mut w = World::default();
        w.handle(addr(), hello(3)); // Aegis Warden
        w.take_outbox();
        w.players[0].level = 12;
        for it in [eq_id(5, 5), eq_id(5, 6), eq_id(3, 6), eq_id(1, 6)] {
            give(&mut w, it);
        }
        w.players[0].mastery = [10_000; gear::WT_COUNT];
        w.equip(0, eq_id(5, 5), false);
        assert_eq!(me(&w).equipment[6], 0, "no knife, no shield");
        give(&mut w, gear::weapon_id(5, gear::WT_KNIFE));
        w.equip(0, gear::weapon_id(5, gear::WT_KNIFE), false);
        w.equip(0, eq_id(5, 5), false);
        assert_eq!(me(&w).equipment[6], eq_id(5, 5), "shield goes with a knife");
        w.equip(0, eq_id(5, 6), false);
        w.equip(0, eq_id(3, 6), false);
        assert_eq!(
            (me(&w).equipment[7], me(&w).equipment[8]),
            (eq_id(5, 6), eq_id(3, 6)),
            "two rings"
        );
        w.equip(0, eq_id(1, 6), false);
        assert_eq!(
            me(&w).equipment[7],
            eq_id(1, 6),
            "a third ring replaces the first"
        );
    }

    #[test]
    fn two_handed_weapons_put_the_shield_away_and_mastery_gates_high_sets() {
        let mut w = joined();
        w.players[0].level = 12;
        w.players[0].mastery = [10_000; gear::WT_COUNT];
        let knife = gear::weapon_id(5, gear::WT_KNIFE);
        let sword = gear::weapon_id(5, gear::WT_SWORD);
        let mace = gear::weapon_id(5, gear::WT_MACE);
        for it in [knife, sword, mace, eq_id(5, 5)] {
            give(&mut w, it);
        }
        w.equip(0, knife, false);
        w.equip(0, eq_id(5, 5), false);
        assert_eq!(me(&w).equipment[6], eq_id(5, 5));
        w.equip(0, sword, false);
        assert_eq!(
            (me(&w).equipment[5], me(&w).equipment[6]),
            (sword, eq_id(5, 5)),
            "one hand: a sword keeps the shield"
        );
        w.equip(0, mace, true);
        assert_eq!(me(&w).equipment[5], sword, "auto-equip never replaces");
        w.equip(0, mace, false);
        assert_eq!(
            (me(&w).equipment[5], me(&w).equipment[6]),
            (mace, 0),
            "two hands: shield back to the pack"
        );
        w.unequip(0, gear::SLOT_WEAPON);
        // untrained players can wear the first set (levels 1-5) of any type, but not the second
        let mut w = joined();
        w.players[0].level = 8;
        let low = gear::weapon_id(1, gear::WT_BOW);
        let mid = gear::weapon_id(3, gear::WT_BOW);
        give(&mut w, low);
        give(&mut w, mid);
        w.equip(0, mid, false);
        assert_eq!(me(&w).equipment[5], 0, "second set needs mastery 3");
        w.equip(0, low, false);
        assert_eq!(me(&w).equipment[5], low, "first set is open to everyone");
        w.players[0].mastery[gear::WT_BOW as usize] = 90;
        w.equip(0, mid, false);
        assert_eq!(me(&w).equipment[5], mid, "mastery 3 unlocks it");
    }

    #[test]
    fn saved_characters_come_back_with_progress_gear_mastery_and_flags() {
        let mut w = World::default();
        w.handle(addr(), ClientMsg::Hello { name: "a".into(), class: 1, token: 99, app: [1, 3, 5, 7, 2, 1, 3] });
        w.take_outbox();
        w.players[0].level = 6;
        w.players[0].xp = story::XP_TO_LEVEL[5] + 5;
        w.players[0].mastery[gear::WT_GUN as usize] = 123;
        w.players[0].done = vec![1001];
        w.players[0].flags = vec!["rising_water_done"];
        w.players[0].x = 12.5;
        w.players[0].y = -7.0;
        let gun = gear::weapon_id(1, gear::WT_GUN);
        give(&mut w, gun);
        w.equip(0, gun, false);
        w.handle(addr(), ClientMsg::Stance { seq: 5, relaxed: true });
        let save = w.to_save(0);
        // a different world (server restart), a different address, a different class request: the save wins
        let mut w2 = World::default();
        let a2 = addr_n(9);
        let reply = w2.join(a2, 4, "Tester", 99, Some(&save), [0; 7]);
        assert!(matches!(reply, Some(ServerMsg::Welcome { .. })));
        let p = &w2.players[0];
        assert_eq!((p.class, p.level, p.token), (1, 6, 99), "class comes from the save");
        assert_eq!(p.mastery[gear::WT_GUN as usize], 123);
        assert_eq!((p.equipment[5], p.relaxed, p.x, p.y), (gun, true, 12.5, -7.0));
        assert!(p.flags.contains(&"rising_water_done") && p.done == vec![1001]);
        assert_eq!(p.look[5] & 8, 8, "stance restored");
        assert_eq!(p.hp, p.max_hp());
        assert_eq!(p.app, [1, 3, 5, 7, 2, 1, 3], "appearance saved and restored");
    }

    #[test]
    fn new_persisted_characters_get_the_starter_kit_and_a_clean_appearance() {
        for (class, wt, shield) in [(1u16, gear::WT_GUN, false), (3, gear::WT_KNIFE, true), (6, gear::WT_STAFF, false), (4, gear::WT_SWORD, false)] {
            let mut w = if class >= 4 { World::new(&content::zone::ASH_PEAK) } else { World::default() };
            w.handle(addr(), ClientMsg::Hello { name: "n".into(), class, token: 5, app: [9, 200, 200, 200, 200, 200, 200] });
            let p = &w.players[0];
            assert_eq!(p.app, [1, 7, 12, 12, 5, 4, 6], "out-of-range appearance is clamped");
            let fam = gear::FAMILIES.iter().find(|f| f.race == p.race && f.tier == 0).unwrap().id;
            assert_eq!(p.equipment[gear::SLOT_WEAPON as usize], gear::weapon_id(fam, wt), "class {class}");
            assert_eq!(p.equipment[gear::SLOT_SHIELD as usize] != 0, shield, "class {class}");
            assert!(p.equipment[..5].iter().all(|&i| i != 0), "full armor set");
            assert!(p.look[1] != 0);
        }
        let mut w = World::default();
        w.handle(addr(), hello(1));
        assert!(w.players[0].equipment.iter().all(|&i| i == 0), "token 0 (tests, bots): no kit");
    }

    #[test]
    fn corrupt_saves_are_sanitised_and_leavers_are_saved_once() {
        let mut w = World::default();
        let mut bad = store::SaveData { version: store::SAVE_VERSION, class: 1, level: 999, xp: 0, x: f32::NAN, y: 1e9, ..Default::default() };
        bad.items = vec![(424242, 1, 0, 1), (gear::weapon_id(1, gear::WT_SWORD), 1, 0, 2)];
        bad.next_uid = 3;
        bad.equipment = vec![
            (424242, 1, 0),
            (0, 0, 0),
            (0, 0, 0),
            (0, 0, 0),
            (0, 0, 0),
            (gear::weapon_id(3, gear::WT_BOW), 2, 0),
        ];
        bad.flags = vec!["not_a_real_flag".into()];
        w.join(addr(), 1, "Tester", 7, Some(&bad), [0; 7]);
        let p = &w.players[0];
        assert_eq!(p.level, story::MAX_LEVEL);
        assert!(p.x.is_finite() && p.y.abs() < MAP_HALF);
        assert_eq!(p.items.len(), 1, "unknown item dropped");
        assert_eq!(p.equipment[0], 0, "worn id not in the pack is ignored");
        assert_eq!(p.equipment[5], 0, "not carried: not worn");
        assert!(p.flags.is_empty());
        w.take_saves();
        w.tick += IDLE_TICKS + 5;
        w.tick();
        let saves = w.take_saves();
        assert_eq!(saves.len(), 1);
        assert_eq!(saves[0].0, 7);
    }

    #[test]
    fn consumables_stack_to_99_and_one_bag_holds_25_slots() {
        let mut w = joined();
        w.add_item(0, story::POTION_HP_S, 150);
        let stacks: Vec<(u32, u32)> = me(&w).items.iter().map(|s| (s.id, s.count)).collect();
        assert_eq!(stacks, vec![(story::POTION_HP_S, 99), (story::POTION_HP_S, 51)], "two stacks");
        w.add_item(0, story::POTION_HP_S, 48);
        assert_eq!(me(&w).items[1].count, 99, "tops up the open stack first");
        // fill every slot with distinct gear, then more is refused and never deleted
        w.players[0].items.clear();
        for k in 0..30u32 {
            w.add_item(0, eq_id((k % 6) as u8, (k as usize / 6) % 8), 1);
        }
        assert_eq!(me(&w).items.len(), BAG_SLOTS, "one bag = 25 slots");
        let before = me(&w).items.clone();
        w.add_item(0, story::POTION_FP_S, 5);
        assert_eq!(me(&w).items, before, "a full bag takes nothing and loses nothing already carried");
        w.players[0].bags = 2;
        w.add_item(0, story::POTION_FP_S, 5);
        assert!(me(&w).items.iter().any(|s| s.id == story::POTION_FP_S && s.count == 5), "a second bag opens 25 more slots");
    }

    #[test]
    fn potions_heal_with_a_cooldown_and_are_not_wasted_at_full() {
        let mut w = joined();
        w.players[0].items.clear();
        w.add_item(0, story::POTION_HP_S, 3);
        w.add_item(0, story::POTION_FP_S, 2);
        let full = me(&w).max_hp();
        w.use_item(0, 0);
        assert_eq!(me(&w).items[0].count, 3, "full HP: nothing consumed");
        w.players[0].hp = 10;
        w.use_item(0, 0);
        assert_eq!(me(&w).hp, 130.min(full));
        assert_eq!(me(&w).items[0].count, 2);
        w.players[0].hp = 10;
        w.use_item(0, 0);
        assert_eq!(me(&w).hp, 10, "cooldown: the second sip must wait");
        w.tick += POTION_COOLDOWN_TICKS + 1;
        w.use_item(0, 0);
        assert_eq!(me(&w).items[0].count, 1);
        // a different kind is independent
        w.players[0].resource = 10;
        w.use_item(0, 1);
        assert_eq!(me(&w).resource, 50);
        // using the last one removes the slot
        w.tick += POTION_COOLDOWN_TICKS + 1;
        w.players[0].hp = 10;
        w.use_item(0, 0);
        assert!(!me(&w).items.iter().any(|s| s.id == story::POTION_HP_S));
        w.use_item(0, 90); // out of range: ignored
    }

    #[test]
    fn running_costs_energy_exhaustion_forces_a_walk_and_standing_restores_it() {
        let mut w = joined();
        let x0 = me(&w).x;
        w.handle(addr(), ClientMsg::Run { seq: 60, on: true });
        w.handle(addr(), ClientMsg::Input { seq: 61, dir_x: 1.0, dir_y: 0.0 });
        for _ in 0..TICK_HZ {
            w.tick();
        }
        let run_dist = me(&w).x - x0;
        assert!(run_dist > SPEED * 1.4, "one second of running is about {} m, got {run_dist}", SPEED * RUN_MULT);
        assert!(me(&w).energy < ENERGY_MAX - 10.0);
        for _ in 0..(TICK_HZ * 15 / 2) {
            w.tick();
        }
        assert!(me(&w).exhausted && me(&w).energy < 3.0, "ran dry after about 8.3 s of running");
        let x1 = me(&w).x;
        for _ in 0..TICK_HZ {
            w.tick();
        }
        assert!(me(&w).x - x1 <= SPEED * 1.05, "exhausted: walking only");
        w.handle(addr(), ClientMsg::Input { seq: 62, dir_x: 0.0, dir_y: 0.0 });
        for _ in 0..(TICK_HZ * 4) {
            w.tick();
        }
        assert!(!me(&w).exhausted && me(&w).energy > EXHAUST_RECOVER, "standing restores energy and ends the exhaustion");
    }

    #[test]
    fn fp_grows_with_level_and_refills_on_level_up_and_death() {
        let mut w = joined();
        assert_eq!(me(&w).max_fp(), content::RESOURCE_MAX);
        w.players[0].resource = 3;
        w.add_xp(0, 100);
        assert_eq!(me(&w).level, 2);
        assert_eq!(me(&w).max_fp(), content::RESOURCE_MAX + FP_PER_LEVEL);
        assert_eq!(me(&w).resource, me(&w).max_fp(), "level up refills FP");
        w.players[0].level = 12;
        assert_eq!(me(&w).max_fp(), content::RESOURCE_MAX + FP_PER_LEVEL * 11);
    }

    #[test]
    fn new_characters_carry_potions_and_saves_keep_bags() {
        let mut w = World::default();
        w.handle(addr(), ClientMsg::Hello { name: "n".into(), class: 1, token: 5, app: [0; 7] });
        let p = &w.players[0];
        assert!(p.items.iter().any(|s| s.id == story::POTION_HP_S && s.count == 10));
        assert!(p.items.iter().any(|s| s.id == story::POTION_FP_S && s.count == 10));
        assert_eq!(p.bags, 1);
        let mut w2 = World::default();
        w.players[0].bags = 3;
        let save = w.to_save(0);
        w2.join(addr_n(4), 1, "Tester", 5, Some(&save), [0; 7]);
        assert_eq!(w2.players[0].bags, 3);
        let mut bad = save.clone();
        bad.bags = 99;
        let mut w3 = World::default();
        w3.join(addr_n(5), 1, "Tester", 6, Some(&bad), [0; 7]);
        assert_eq!(w3.players[0].bags, MAX_BAGS, "bag count is clamped to 5");
    }

    #[test]
    fn vein_touched_mobs_leave_mustika_grain() {
        let mut w = joined();
        let grain = |w: &World| -> u32 {
            w.players[0]
                .items
                .iter()
                .filter(|s| s.id == story::MUSTIKA_GRAIN)
                .map(|s| s.count)
                .sum()
        };
        let imp = content::zone::mob_def(content::MOB_SLAG_IMP).unwrap();
        let mut got = 0;
        for _ in 0..400 {
            w.players[0].items.clear();
            w.roll_drop(0, imp);
            got += grain(&w);
        }
        assert!(got > 0, "slag imps leave grain sometimes");
        let boss = content::zone::mob_def(content::MOB_SLAG_COLOSSUS).unwrap();
        for _ in 0..40 {
            w.players[0].items.clear();
            w.roll_drop(0, boss);
            let n = grain(&w);
            assert!((1..=3).contains(&n), "the colossus always pays 1-3 grains, got {n}");
        }
        let hare = content::zone::mob_def(content::MOB_ARCA_KARAT).unwrap();
        for _ in 0..400 {
            w.players[0].items.clear();
            w.roll_drop(0, hare);
            assert_eq!(grain(&w), 0, "only Vein-touched mobs carry grain");
        }
    }

    #[test]
    fn kills_drop_junk_potions_kepeng_and_every_kind_has_variety() {
        let mut w = joined();
        for kind in 1..=14u16 {
            let n = content::loot::junk(kind).len();
            assert!(n >= 1, "mob {kind} has something to sell");
        }
        for kind in [1u16, 2, 3, 4, 5, 6, 9, 10, 11, 12] {
            assert!(content::loot::junk(kind).len() >= 2, "common mob {kind}: a common and a rare junk drop");
        }
        let mi = mob_idx(&w, content::MOB_LAGOON_SKITTER);
        let def = w.mobs[mi].def;
        let mut kinds = std::collections::HashSet::new();
        for _ in 0..400 {
            w.players[0].items.clear();
            let k0 = w.players[0].kepeng;
            w.roll_drop(0, def);
            for s in &w.players[0].items {
                let id = s.id;
                kinds.insert(id);
            }
            if w.players[0].kepeng > k0 {
                kinds.insert(0);
            }
        }
        assert!(kinds.contains(&0), "kepeng sometimes drops");
        assert!(kinds.iter().any(|&id| id >= 9701 && id < 9800), "junk drops");
        assert!(kinds.iter().any(|&id| id == story::POTION_HP_S || id == story::POTION_FP_S), "potions drop");
        assert!(kinds.iter().any(|&id| id >= 10_000), "gear drops");
        assert!(kinds.len() >= 5, "at least five different things over 400 kills, got {kinds:?}");
    }

    fn near_trader(w: &mut World, npc: u16) {
        let n = story::npc(npc).unwrap();
        teleport(w, n.x + 1.0, n.y);
    }

    #[test]
    fn traders_buy_and_sell_with_range_funds_and_space_checks() {
        let mut w = joined(); // Atlantean zone: trader Sarimah
        let t = story::NPC_SARIMAH;
        w.players[0].kepeng = 100;
        w.players[0].items.clear();
        // too far away
        teleport(&mut w, 50.0, 50.0);
        w.buy(0, t, story::POTION_HP_S, 1);
        assert!(w.players[0].items.is_empty() && w.players[0].kepeng == 100, "out of range");
        near_trader(&mut w, t);
        w.buy(0, t, story::POTION_HP_S, 3);
        assert_eq!(me(&w).kepeng, 100 - 36);
        assert_eq!(me(&w).items.len(), 1);
        assert_eq!((me(&w).items[0].id, me(&w).items[0].count), (story::POTION_HP_S, 3));
        w.buy(0, t, story::POTION_HP_M, 5); // 5 x 36 > what is left
        assert_eq!(me(&w).kepeng, 64, "cannot afford: nothing changes");
        w.buy(0, 9_999, story::POTION_HP_S, 1);
        w.buy(0, t, 10_001, 1); // the trader does not sell that
        assert_eq!(me(&w).kepeng, 64);
        // selling: junk pays, equipped gear needs to come off, quest items are refused
        w.add_item(0, 9701, 4);
        let slot = me(&w).items.iter().position(|s| s.id == 9701).unwrap();
        w.sell(0, t, slot, 3);
        assert_eq!(me(&w).kepeng, 64 + 4 * 3);
        assert!(me(&w).items.iter().any(|s| s.id == 9701 && s.count == 1));
        w.add_item(0, story::ITEM_CONDUIT_SHARD, 1);
        let q = me(&w).items.iter().position(|s| s.id == story::ITEM_CONDUIT_SHARD).unwrap();
        w.sell(0, t, q, 1);
        assert!(me(&w).items.iter().any(|s| s.id == story::ITEM_CONDUIT_SHARD), "quest items are not for sale");
        let k = me(&w).kepeng;
        w.players[0].level = 12;
        let sword = gear::weapon_id(1, gear::WT_KNIFE);
        w.add_item(0, sword, 1);
        w.equip(0, sword, false);
        let at = me(&w).items.iter().position(|s| s.id == sword).unwrap();
        w.sell(0, t, at, 1);
        assert!(me(&w).items.iter().any(|s| s.id == sword) && me(&w).kepeng == k, "worn gear stays");
    }

    #[test]
    fn bags_are_bought_in_order_and_traders_always_pay_less_than_they_ask() {
        let mut w = joined();
        let t = story::NPC_SARIMAH;
        near_trader(&mut w, t);
        w.players[0].kepeng = 10_000;
        w.buy(0, t, story::BAG_ITEM_BASE + 2, 1); // bag 3 before bag 2
        assert_eq!(me(&w).bags, 1);
        w.buy(0, t, story::BAG_ITEM_BASE + 1, 1);
        assert_eq!((me(&w).bags, me(&w).kepeng), (2, 10_000 - 150));
        w.buy(0, t, story::BAG_ITEM_BASE + 1, 1); // the same one again
        assert_eq!(me(&w).bags, 2, "no double purchase");
        for npc in [story::NPC_SARIMAH, story::NPC_RANGGA] {
            for e in content::shop::stock(npc) {
                let d = story::item(e.item).unwrap();
                assert!(e.price > 0, "{}", d.name);
                if e.item < story::BAG_ITEM_BASE || e.item > story::BAG_ITEM_BASE + 4 {
                    assert!(story::sell_price(d) < e.price, "{}: sell {} must be below ask {}", d.name, story::sell_price(d), e.price);
                }
            }
        }
    }

    #[test]
    fn kepeng_is_conserved_across_drops_trades_and_saves() {
        let mut w = World::default();
        w.handle(addr(), ClientMsg::Hello { name: "n".into(), class: 1, token: 5, app: [0; 7] });
        assert_eq!(me(&w).kepeng, 30, "starter purse");
        let wallets = |w: &World| w.players.iter().map(|p| p.kepeng).sum::<u64>();
        assert_eq!(w.kepeng_minted - w.kepeng_burned, wallets(&w));
        let mi = mob_idx(&w, content::MOB_LAGOON_SKITTER);
        let def = w.mobs[mi].def;
        for _ in 0..50 {
            w.roll_drop(0, def);
        }
        near_trader(&mut w, story::NPC_SARIMAH);
        let items = w.players[0].items.clone();
        for slot in (0..items.len()).rev() {
            w.sell(0, story::NPC_SARIMAH, slot, 99);
        }
        w.buy(0, story::NPC_SARIMAH, story::POTION_HP_S, 4);
        w.buy(0, story::NPC_SARIMAH, story::POTION_FP_M, 2);
        assert_eq!(w.kepeng_minted - w.kepeng_burned, wallets(&w), "minted minus burned equals what players hold");
        let save = w.to_save(0);
        assert_eq!(save.kepeng, me(&w).kepeng);
        let mut w2 = World::default();
        w2.join(addr_n(7), 1, "Tester", 5, Some(&save), [0; 7]);
        assert_eq!(w2.players[0].kepeng, save.kepeng);
        assert_eq!(w2.kepeng_minted - w2.kepeng_burned, w2.players[0].kepeng);
    }

    #[test]
    fn every_kepeng_and_grain_change_leaves_a_journal_line() {
        let mut w = World::default();
        w.handle(addr(), ClientMsg::Hello { name: "n".into(), class: 1, token: 5, app: [0; 7] });
        let id = w.players[0].id;
        w.mint_kepeng(0, 40, "test purse");
        assert!(w.burn_kepeng(0, 15, "test shop"));
        w.add_item_why(0, story::MUSTIKA_GRAIN, 2, "test mine");
        w.burn_spirit_grain(0, 1, "test rite");
        let (mut credited, mut debited) = (0u64, 0u64);
        let (mut grain_in, mut grain_out) = (0u64, 0u64);
        for e in w.journal() {
            match e {
                ledger::Entry::Credit { to, currency, amount, .. } if to == id => match currency {
                    Currency::Kepeng => credited += amount,
                    Currency::Grain => grain_in += amount,
                },
                ledger::Entry::Debit { from, currency, amount, .. } if from == id => match currency {
                    Currency::Kepeng => debited += amount,
                    Currency::Grain => grain_out += amount,
                },
                _ => {}
            }
        }
        assert_eq!((credited, debited), (70, 15), "starter purse + test purse, then the shop");
        assert_eq!((grain_in, grain_out), (2, 1), "mined grain and the rite's grain");
        assert_eq!(w.kepeng_minted - w.kepeng_burned, w.players[0].kepeng);
        assert_eq!(grain_count(&w), 1, "one grain survived the burn");
    }

    #[test]
    fn skill_ranks_grow_by_use_on_fitting_monsters_and_scale_effect_and_cost() {
        let mut w = joined();
        let mi = mob_idx(&w, content::MOB_LAGOON_SKITTER);
        let lvl = w.mobs[mi].def.level;
        w.players[0].level = lvl; // a fitting target
        let rail = 201u16;
        let cast_once = |w: &mut World, mi: usize| {
            w.players[0].cooldowns = [0; 16];
            w.players[0].resource = 100;
            w.mobs[mi].hp = w.mobs[mi].def.hp;
            w.mobs[mi].x = w.players[0].x + 2.0;
            w.mobs[mi].y = w.players[0].y;
            let id = w.mobs[mi].id;
            w.cast(0, rail, id);
        };
        for _ in 0..29 {
            cast_once(&mut w, mi);
        }
        assert_eq!(w.players[0].skill_uses[1], 29);
        assert_eq!(content::rank_for(w.players[0].skill_uses[1]), 1);
        cast_once(&mut w, mi);
        assert_eq!(content::rank_for(w.players[0].skill_uses[1]), 2, "30 uses: rank 2");
        let sent = msgs(&mut w);
        assert!(sent.iter().any(|m| matches!(m, ServerMsg::Skills { skills } if skills.iter().any(|s| s.id == 201 && s.rank == 2 && s.next == 90))));
        // rank 2 costs 6 percent more and hits 12 percent harder
        w.players[0].cooldowns = [0; 16];
        w.players[0].resource = 100;
        w.mobs[mi].hp = w.mobs[mi].def.hp;
        let before = w.mobs[mi].hp;
        let id = w.mobs[mi].id;
        w.cast(0, rail, id);
        let dealt = before - w.mobs[mi].hp;
        let base = w.players[0].weapon_damage() * 110 / 100;
        assert!(dealt > base, "rank 2 hits harder than the base {base}: dealt {dealt}");
        assert_eq!(100 - w.players[0].resource, content::rank_cost(2, 10));
        // a monster far below the caster (grey) trains nothing
        w.players[0].level = lvl + 8;
        let uses = w.players[0].skill_uses[1];
        cast_once(&mut w, mi);
        assert_eq!(w.players[0].skill_uses[1], uses, "grey targets do not train skills");
        // ranks survive a save
        let save = w.to_save(0);
        let mut w2 = World::default();
        w2.join(addr_n(3), 1, "Tester", 5, Some(&save), [0; 7]);
        assert_eq!(w2.players[0].skill_uses[1], uses);
    }

    #[test]
    fn level_up_job_needs_every_trial_picks_the_trained_style_and_locks_the_weapon_type() {
        let mut w = joined(); // Lattice Gunner: styles gun and knife
        let master = story::NPC_WIRAGUNA;
        let n = story::npc(master).unwrap();
        teleport(&mut w, n.x + 1.0, n.y);
        w.players[0].level = 30;
        // gun trained more than knife, 6 mastery levels (360 points)
        w.players[0].mastery[gear::WT_GUN as usize] = 360;
        w.players[0].mastery[gear::WT_KNIFE as usize] = 50;
        w.players[0].skill_uses = [0, 340, 340, 340, 340, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        w.players[0].road_kills = 59;
        w.advance_job(0, master);
        assert_eq!(me(&w).job_tier, 1, "one kill short of the Trial of the Road");
        let (_, next, rows, ok) = w.job_status(0);
        assert!(!ok && next == "Lattice Gunner II - Gun" && rows.len() == 4);
        w.players[0].road_kills = 60;
        // too far from the master
        teleport(&mut w, 40.0, 40.0);
        w.advance_job(0, master);
        assert_eq!(me(&w).job_tier, 1, "must stand next to the job master");
        teleport(&mut w, n.x + 1.0, n.y);
        // a knife is in hand when advancing into the gun style: it goes back into the bag
        let knife = gear::weapon_id(1, gear::WT_KNIFE);
        give(&mut w, knife);
        w.equip(0, knife, false);
        assert_eq!(me(&w).equipment[5], knife);
        w.advance_job(0, master);
        assert!(
            msgs(&mut w).iter().any(|m| matches!(m, ServerMsg::Notice { text, .. } if text.contains("Larasati"))),
            "the new specialist is pointed at their trial master"
        );
        assert_eq!((me(&w).job_tier, me(&w).job_branch, me(&w).road_kills), (2, gear::WT_GUN, 0));
        assert_eq!(me(&w).equipment[5], 0, "the old weapon was taken off");
        w.equip(0, knife, false);
        assert_eq!(me(&w).equipment[5], 0, "tier 2 locks the weapon type to the style");
        let gun = gear::weapon_id(1, gear::WT_GUN);
        give(&mut w, gun);
        w.equip(0, gun, false);
        assert_eq!(me(&w).equipment[5], gun);
        // tier 3 needs level 40
        let (_, _, _, ok3) = w.job_status(0);
        assert!(!ok3);
        let save = w.to_save(0);
        let mut w2 = World::default();
        w2.join(addr_n(8), 1, "Tester", 5, Some(&save), [0; 7]);
        assert_eq!((w2.players[0].job_tier, w2.players[0].job_branch), (2, gear::WT_GUN));
        // a hand-edited save cannot claim a branch the job does not have
        let mut bad = save.clone();
        bad.job_branch = gear::WT_STAFF;
        let mut w3 = World::default();
        w3.join(addr_n(9), 1, "Tester", 6, Some(&bad), [0; 7]);
        assert_eq!(w3.players[0].job_tier, 1);
    }

    #[test]
    fn the_quest_log_points_at_the_next_thing_to_do() {
        let w = joined();
        // Kill step: the nearest living Crystal Yuyu.
        let hunt = quest::begin(story::quest(1001).unwrap());
        let (x, y, r) = w.step_target(0, &hunt).unwrap();
        assert_eq!(r, 8.0);
        assert!(w.mobs.iter().any(|m| m.kind == content::MOB_LAGOON_SKITTER && m.hp > 0 && m.x == x && m.y == y));
        // Channel step: the node itself.
        let listen = quest::begin(story::quest(1002).unwrap());
        let node = story::NODES.iter().find(|n| n.id == story::NODE_WEEPING_CORE).unwrap();
        assert_eq!(w.step_target(0, &listen), Some((node.x, node.y, 5.0)));
        // Ready to turn in: the giver.
        let mut ready = hunt;
        ready.ready = true;
        let giver = story::npc(story::NPC_ADHISTI).unwrap();
        assert_eq!(w.step_target(0, &ready), Some((giver.x, giver.y, 6.0)));
    }

    #[test]
    fn a_saved_name_wins_over_the_new_devices_default() {
        let mut w = World::default();
        w.join(addr(), 1, "Seruni", 5, None, [0; 7]);
        w.players[0].level = 12;
        let save = w.to_save(0);
        assert_eq!(save.name, "Seruni");

        // A second machine joins with the fallback name; the saved character keeps the name it earned.
        let mut w2 = World::default();
        assert!(w2.join(addr_n(2), 1, "Pelaut", 5, Some(&save), [0; 7]).is_some());
        assert_eq!(w2.players[0].name, "Seruni");
        let sent = msgs(&mut w2);
        assert!(sent.iter().any(|m| matches!(
            m,
            ServerMsg::PlayerNames { names, .. } if names.iter().any(|(_, n)| n == "Seruni")
        )), "the client is told the saved name");
    }

    #[test]
    fn walking_into_a_portal_moves_the_whole_character_to_the_other_world_and_back() {
        let mut hub = World::default();
        let mut pos = World::new(&zone::POS_GAPURA);
        hub.handle(addr(), ClientMsg::Hello { name: "n".into(), class: 1, token: 5, app: [0; 7] });
        hub.players[0].level = 10;
        hub.players[0].kepeng = 777;
        hub.players[0].skill_uses[1] = 45;
        hub.players[0].mastery[gear::WT_GUN as usize] = 99;
        let items = hub.players[0].items.clone();
        let (gx, gy) = (zone::KEMUNING.portals[0].x, zone::KEMUNING.portals[0].y);
        hub.players[0].x = gx - 0.5;
        hub.players[0].y = gy;
        for _ in 0..(TICK_HZ - 2) {
            hub.tick();
        }
        assert!(hub.take_transfers().is_empty(), "one second in the ring is needed");
        for _ in 0..4 {
            hub.tick();
        }
        let t = hub.take_transfers();
        assert_eq!(t.len(), 1);
        let (a, to, x, y) = t[0];
        assert_eq!(to, 2);
        let p = hub.detach(a).expect("detached");
        assert!(hub.players.is_empty() && hub.index.is_empty() && hub.by_id.is_empty());
        assert!(pos.attach(p, x, y).is_ok());
        let me2 = &pos.players[0];
        assert_eq!((me2.kepeng, me2.skill_uses[1], me2.mastery[gear::WT_GUN as usize]), (777, 45, 99), "nothing is lost");
        assert_eq!(me2.items, items);
        assert_eq!((me2.x, me2.y), (x, y));
        let out = pos.take_outbox();
        assert!(out.iter().any(|(_, m)| matches!(m, ServerMsg::Zone { name, .. } if name == "Pos Gapura")), "the client is told about the new zone");
        assert!(out.iter().any(|(_, m)| matches!(m, ServerMsg::Inventory { .. })));
        // the arrival spot is outside the return ring, and the return portal ignores you for 4 seconds
        let back = &zone::POS_GAPURA.portals[0];
        pos.players[0].x = back.x;
        pos.players[0].y = back.y;
        for _ in 0..(TICK_HZ * 2) {
            pos.tick();
        }
        assert!(pos.take_transfers().is_empty(), "no bouncing right after arriving");
        for _ in 0..(TICK_HZ * 4) {
            pos.tick();
        }
        let t = pos.take_transfers();
        assert_eq!(t.len(), 1);
        assert_eq!(t[0].1, 0, "the way back leads to the hub");
    }

    #[test]
    fn portals_keep_low_level_characters_out_with_a_message() {
        let mut hub = World::default();
        hub.handle(addr(), hello(1));
        hub.take_outbox();
        let pt = &zone::KEMUNING.portals[0];
        hub.players[0].x = pt.x;
        hub.players[0].y = pt.y;
        for _ in 0..(TICK_HZ * 5) {
            hub.tick();
        }
        assert!(hub.take_transfers().is_empty());
        let out = hub.take_outbox();
        assert!(out.iter().any(|(_, m)| matches!(m, ServerMsg::Notice { text, .. } if text.contains("level 8"))));
        // leaving the ring resets the timer
        hub.players[0].level = 9;
        hub.players[0].x = pt.x + 10.0;
        hub.tick();
        assert_eq!(hub.players[0].portal_ticks, 0);
    }

    #[test]
    fn stance_shows_in_the_weapon_look_byte() {
        let mut w = joined();
        let sword = gear::weapon_id(1, gear::WT_SWORD);
        give(&mut w, sword);
        w.equip(0, sword, false);
        let drawn = me(&w).look[5];
        assert!(drawn & 8 == 0 && drawn & 7 == gear::WT_SWORD);
        assert_eq!(drawn >> 4, 1, "Tarumanagara is set tier 0, stored as 1");
        let spear = gear::weapon_id(1, gear::WT_SPEAR);
        let special = gear::weapon_id(1, gear::WT_SPECIAL);
        let code = |id: u32| { let d = story::item(id).unwrap(); let tier = gear::family_tier(d.family) as u8 + 1; (((tier) << 4) | (d.wtype & 7), d.wtype) };
        assert_eq!(code(spear).1, gear::WT_SPEAR);
        assert_eq!(code(special).0 & 7, 7, "special fits the low three bits; bit 7 stays free");
        assert_eq!(code(special).0 & 8, 0, "type bits never touch the stance bit");
        let _ = spear;
        w.handle(
            addr(),
            ClientMsg::Stance {
                seq: 50,
                relaxed: true,
            },
        );
        assert_eq!(
            me(&w).look[5],
            drawn | 8,
            "relaxed sets bit 3, weapon type kept"
        );
        w.handle(
            addr(),
            ClientMsg::Stance {
                seq: 51,
                relaxed: false,
            },
        );
        assert_eq!(me(&w).look[5], drawn);
        w.handle(
            addr(),
            ClientMsg::Stance {
                seq: 52,
                relaxed: true,
            },
        );
        w.unequip(0, gear::SLOT_WEAPON);
        assert_eq!(me(&w).look[5], 0, "no weapon: nothing to hide");
    }

    #[test]
    fn basic_attack_reach_depends_on_the_weapon_type() {
        let mut w = joined();
        let knife = gear::weapon_id(1, gear::WT_KNIFE);
        let bow = gear::weapon_id(1, gear::WT_BOW);
        give(&mut w, knife);
        give(&mut w, bow);
        let mi = mob_idx(&w, content::MOB_LAGOON_SKITTER);
        w.mobs[mi].x = me(&w).x + 6.0;
        w.mobs[mi].y = me(&w).y;
        let target = w.mobs[mi].id;
        let hp0 = w.mobs[mi].hp;
        w.equip(0, knife, false);
        let mut seq = 100;
        w.handle(addr(), ClientMsg::Attack { seq, target });
        assert_eq!(w.mobs[mi].hp, hp0, "a knife does not reach 6 m");
        w.equip(0, bow, false);
        w.unequip(0, gear::SLOT_WEAPON);
        w.equip(0, bow, false);
        seq += 1;
        w.tick += 100;
        w.handle(addr(), ClientMsg::Attack { seq, target });
        assert!(w.mobs[mi].hp < hp0, "a bow does");
    }

    #[test]
    fn kills_train_only_the_weapon_type_in_hand() {
        let mut w = joined();
        let sword = gear::weapon_id(1, gear::WT_SWORD);
        give(&mut w, sword);
        w.equip(0, sword, false);
        let mi = mob_idx(&w, content::MOB_LAGOON_SKITTER);
        w.mobs[mi].x = me(&w).x + 1.0;
        w.mobs[mi].y = me(&w).y;
        w.hit_mob(0, mi, 1_000_000);
        assert!(me(&w).mastery[gear::WT_SWORD as usize] > 0);
        assert_eq!(
            me(&w).mastery.iter().sum::<u32>(),
            me(&w).mastery[gear::WT_SWORD as usize],
            "only the sword trains"
        );
        assert!(msgs(&mut w)
            .iter()
            .any(|m| matches!(m, ServerMsg::Mastery { .. })));
    }

    #[test]
    fn rewards_auto_equip_into_empty_slots_but_never_replace() {
        let mut w = joined();
        w.add_item(0, story::ITEM_RAIL_CARBINE, 1);
        assert_eq!(
            me(&w).equipment[gear::SLOT_WEAPON as usize],
            story::ITEM_RAIL_CARBINE,
            "first weapon goes on"
        );
        give(&mut w, eq_id(1, 8));
        w.add_item(0, eq_id(1, 8), 1);
        assert_eq!(
            me(&w).equipment[5],
            story::ITEM_RAIL_CARBINE,
            "auto-equip does not swap"
        );
        w.equip(0, eq_id(1, 8), false);
        assert_eq!(
            me(&w).equipment[5],
            eq_id(1, 8),
            "an explicit request swaps"
        );
    }

    #[test]
    fn armor_reduces_incoming_damage() {
        let mut bare = joined();
        bare.players[0].level = 12;
        bare.players[0].hp = bare.players[0].max_hp();
        bare.damage_player(0, 60, 1_000_001);
        let lost_bare = bare.players[0].max_hp() - bare.players[0].hp;
        let mut armored = joined();
        armored.players[0].level = 12;
        for k in [0usize, 1, 2, 3, 4] {
            give(&mut armored, eq_id(5, k));
            armored.equip(0, eq_id(5, k), false);
        }
        armored.players[0].hp = armored.players[0].max_hp();
        armored.damage_player(0, 60, 1_000_001);
        let lost_armored = armored.players[0].max_hp() - armored.players[0].hp;
        assert!(lost_armored < lost_bare, "{lost_armored} vs {lost_bare}");
    }

    #[test]
    fn worn_gear_shows_in_snapshots_for_everyone() {
        let mut w = World::default();
        w.handle(addr_n(0), hello(1));
        w.handle(addr_n(1), hello(1));
        w.take_outbox();
        w.players[0].level = 12;
        give(&mut w, eq_id(5, 1));
        w.equip(0, eq_id(5, 1), false);
        w.tick();
        let observer = w.snapshot_for(1);
        if let ServerMsg::Snapshot { players, .. } = observer {
            let seen = players.iter().find(|p| p.id == w.players[0].id).unwrap();
            assert_eq!(seen.look[1], (2 + 1) << 4, "Majapahit upper body, set tier 2");
            assert_eq!(seen.look[0], 0);
        } else {
            panic!("snapshot expected");
        }
    }

    #[test]
    fn bosses_always_drop_gear_of_their_band_and_normal_mobs_sometimes() {
        let mut w = joined();
        w.players[0].level = 10;
        let boss = w.mobs.iter().position(|m| m.def.boss).unwrap();
        let (bx, by) = (w.mobs[boss].x, w.mobs[boss].y);
        teleport(&mut w, bx + 1.0, by);
        let before = me(&w).items.len();
        w.mobs[boss].x = me(&w).x + 1.0;
        w.mobs[boss].y = me(&w).y;
        w.hit_mob(0, boss, 1_000_000);
        assert!(
            me(&w).items.len() > before,
            "the Twelfth Core leaves something"
        );
        let new_item = me(&w).items.last().unwrap().id;
        assert_eq!(
            story::item(new_item).unwrap().family,
            3,
            "second set (Lv 6-10) for level 10 Atlanteans"
        );
        let mut drops = 0;
        for _ in 0..200 {
            let mi = mob_idx(&w, content::MOB_LAGOON_SKITTER);
            w.mobs[mi].hp = w.mobs[mi].def.hp;
            w.mobs[mi].x = me(&w).x + 1.0;
            w.mobs[mi].y = me(&w).y;
            let n = me(&w).items.len();
            w.players[0].items.truncate(5);
            let _ = n;
            let before = w.players[0].items.len();
            w.hit_mob(0, mi, 1_000_000);
            if w.players[0].items.len() > before {
                drops += 1;
            }
        }
        assert!(
            (5..60).contains(&drops),
            "about 9% of 200 kills: got {drops}"
        );
    }

    #[test]
    fn inventory_is_capped_and_every_chunk_fits_one_datagram() {
        let mut w = joined();
        w.players[0].level = 12;
        for k in 0..60u32 {
            let fam = (k % 6) as u8;
            w.add_item(0, eq_id(fam, (k as usize / 6) % 9), 1);
        }
        assert!(me(&w).items.len() <= INVENTORY_MAX);
        w.take_outbox();
        w.send_inventory(0);
        let chunks: Vec<ServerMsg> = msgs(&mut w)
            .into_iter()
            .filter(|m| matches!(m, ServerMsg::Inventory { .. }))
            .collect();
        assert!(chunks.len() >= 2);
        for (i, c) in chunks.iter().enumerate() {
            assert!(
                encode(c).len() <= MAX_PACKET,
                "chunk {i} is {} bytes",
                encode(c).len()
            );
            if let ServerMsg::Inventory { chunk, last, .. } = c {
                assert_eq!(*chunk as usize, i);
                assert_eq!(*last, i + 1 == chunks.len());
            }
        }
    }

    #[test]
    fn weeping_core_channel_completes_but_movement_interrupts() {
        let mut w = joined();
        let mut s = 0;
        w.players[0].level = 3;
        w.players[0].done = vec![1001];
        teleport(&mut w, 57.0, 30.0);
        send(&mut w, &mut s, |q| ClientMsg::Interact {
            seq: q,
            target: NPC_BASE + story::NPC_MAHES as u32,
        });
        send(&mut w, &mut s, |q| ClientMsg::Accept {
            seq: q,
            quest: 1002,
        });
        assert_eq!(me(&w).active.len(), 1);
        teleport(&mut w, 60.0, 42.0);
        send(&mut w, &mut s, |q| ClientMsg::Interact {
            seq: q,
            target: NODE_BASE + story::NODE_WEEPING_CORE as u32,
        });
        assert!(me(&w).channel.is_some());
        send(&mut w, &mut s, |q| ClientMsg::Input {
            seq: q,
            dir_x: 1.0,
            dir_y: 0.0,
        });
        tick_n(&mut w, 2);
        assert!(me(&w).channel.is_none(), "walking away breaks the channel");
        assert!(!me(&w).active[0].ready);
        teleport(&mut w, 60.0, 42.0);
        send(&mut w, &mut s, |q| ClientMsg::Input {
            seq: q,
            dir_x: 0.0,
            dir_y: 0.0,
        });
        send(&mut w, &mut s, |q| ClientMsg::Interact {
            seq: q,
            target: NODE_BASE + story::NODE_WEEPING_CORE as u32,
        });
        tick_n(&mut w, 10 * TICK_HZ + 3);
        assert!(
            me(&w).active[0].ready,
            "ten still breaths complete the step"
        );
    }

    #[test]
    fn a_quiet_node_yields_grain_once_a_minute_and_stops_at_the_daily_cap() {
        let mut w = joined();
        teleport(&mut w, 60.0, 42.0);
        let grains = |w: &World| -> u32 {
            w.players[0]
                .items
                .iter()
                .filter(|s| s.id == story::MUSTIKA_GRAIN)
                .map(|s| s.count)
                .sum()
        };
        // No quest wants this node, so the channel is a mining one.
        w.use_node(0, story::NODE_WEEPING_CORE);
        assert!(me(&w).channel.as_ref().is_some_and(|c| c.mine));
        tick_n(&mut w, MINE_SECS as u64 * TICK_HZ + 2);
        assert!(me(&w).channel.is_none());
        assert_eq!(grains(&w), 1, "ten held breaths draw one grain");
        // The node rests for a minute.
        w.use_node(0, story::NODE_WEEPING_CORE);
        assert!(me(&w).channel.is_none(), "a mined node cannot be mined again at once");
        // The tally is per account and stops at 20.
        let day = day_number();
        let token = me(&w).token;
        w.grain_day.insert(token, (day, GRAIN_DAY_CAP));
        w.node_ready.clear();
        w.use_node(0, story::NODE_WEEPING_CORE);
        assert!(me(&w).channel.is_none(), "the daily cap refuses a new channel");
        assert_eq!(grains(&w), 1);
    }

    #[test]
    fn damage_interrupts_a_channel() {
        let mut w = joined();
        w.players[0].level = 3;
        w.players[0].done = vec![1001];
        w.players[0]
            .active
            .push(quest::begin(story::quest(1002).unwrap()));
        teleport(&mut w, 60.0, 42.0);
        w.use_node(0, story::NODE_WEEPING_CORE);
        assert!(me(&w).channel.is_some());
        w.damage_player(0, 3, 1_000_001);
        assert!(me(&w).channel.is_none());
    }

    #[test]
    fn whisper_pier_trigger_completes_the_reach_step() {
        let mut w = joined();
        w.players[0]
            .active
            .push(quest::begin(story::quest(1004).unwrap()));
        teleport(&mut w, 78.0, -60.0);
        tick_n(&mut w, 6);
        assert!(me(&w).active[0].ready);
        assert!(
            msgs(&mut w)
                .iter()
                .any(|m| matches!(m, ServerMsg::Notice { kind: 2, .. })),
            "Seruni's echo is delivered"
        );
    }

    #[test]
    fn trials_open_only_to_the_right_tier_and_level() {
        let open = |job_tier: u8, level: u32| {
            let mut w = joined(); // class 1, Kemuning
            w.players[0].job_tier = job_tier;
            w.players[0].level = level;
            let npc = story::npc(story::NPC_LARASATI).unwrap();
            teleport(&mut w, npc.x + 1.0, npc.y);
            let mut s = 0;
            send(&mut w, &mut s, |q| ClientMsg::Interact {
                seq: q,
                target: NPC_BASE + story::NPC_LARASATI as u32,
            });
            msgs(&mut w)
                .into_iter()
                .find_map(|m| match m {
                    ServerMsg::Dialogue {
                        action, quest, lines, ..
                    } => Some((action, quest, lines)),
                    _ => None,
                })
                .expect("the master answers")
        };
        assert_eq!(open(1, 40).0, 0, "a basic job has no trial to give");
        assert_eq!(open(2, 29).0, 0, "one level short: the gate explains");
        assert!(open(2, 29).2[0].contains("not ready"));
        assert_eq!(open(2, 30).0, 1);
        assert_eq!(open(2, 30).1, 3001);
        assert_eq!(open(3, 40).1, 3101, "the mastery trial replaces the vocation one");
        assert_eq!(open(3, 39).0, 0, "the Lv40 trial still waits for level 40");
    }

    #[test]
    fn accepting_a_trial_puts_it_in_the_log() {
        let mut w = joined();
        w.players[0].job_tier = 2;
        w.players[0].level = 30;
        let npc = story::npc(story::NPC_LARASATI).unwrap();
        teleport(&mut w, npc.x + 1.0, npc.y);
        let mut s = 0;
        send(&mut w, &mut s, |q| ClientMsg::Interact {
            seq: q,
            target: NPC_BASE + story::NPC_LARASATI as u32,
        });
        assert!(msgs(&mut w).iter().any(|m| matches!(
            m,
            ServerMsg::Dialogue {
                action: 1,
                quest: 3001,
                ..
            }
        )));
        send(&mut w, &mut s, |q| ClientMsg::Accept {
            seq: q,
            quest: 3001,
        });
        assert!(me(&w).active.iter().any(|a| a.quest == 3001));
    }

    #[test]
    fn a_trial_counts_only_casts_the_server_lands() {
        let mut w = joined();
        let trial = story::quest(3001).unwrap();
        w.players[0].active.push(quest::begin(trial));
        w.players[0].active[0].step = 1; // Raking Line step
        let mut s = 0;
        let mi = mob_idx(&w, content::MOB_TODAK_BAKAU);
        let id = w.mobs[mi].id;
        let (mx, my) = (w.mobs[mi].x, w.mobs[mi].y);
        teleport(&mut w, mx + 40.0, my);
        send(&mut w, &mut s, |q| ClientMsg::Cast {
            seq: q,
            skill: 202,
            target: id,
        });
        assert_eq!(
            me(&w).active[0].progress, 0,
            "a cast the range check refuses is not the hand the trial asked for"
        );
        teleport(&mut w, mx + 4.0, my);
        send(&mut w, &mut s, |q| ClientMsg::Cast {
            seq: q,
            skill: 202,
            target: id,
        });
        assert_eq!(me(&w).active[0].progress, 1);
    }

    #[test]
    fn the_lv30_vocation_trial_plays_end_to_end() {
        let mut w = joined();
        w.players[0].job_tier = 2;
        w.players[0].level = 30;
        w.players[0].resource = w.players[0].max_fp();
        let mut s = 0;
        let npc = story::npc(story::NPC_LARASATI).unwrap();
        teleport(&mut w, npc.x + 1.0, npc.y);
        send(&mut w, &mut s, |q| ClientMsg::Interact {
            seq: q,
            target: NPC_BASE + story::NPC_LARASATI as u32,
        });
        send(&mut w, &mut s, |q| ClientMsg::Accept {
            seq: q,
            quest: 3001,
        });
        assert!(me(&w).active.iter().any(|a| a.quest == 3001));

        // Step 0: stand at the pier mark.
        teleport(&mut w, 78.0, -60.0);
        tick_n(&mut w, 6);

        // Step 1: two landed Raking Lines.
        for _ in 0..2 {
            let mi = mob_idx(&w, content::MOB_TODAK_BAKAU);
            let id = w.mobs[mi].id;
            let (mx, my) = (w.mobs[mi].x, w.mobs[mi].y);
            teleport(&mut w, mx + 3.0, my);
            w.players[0].cooldowns = [0; 16];
            w.players[0].resource = w.players[0].max_fp();
            cast_at(&mut w, &mut s, 202, id);
            tick_n(&mut w, 2);
        }

        // Step 2: six Mangrove Todak.
        for _ in 0..6 {
            let kill = w
                .mobs
                .iter()
                .position(|m| m.kind == content::MOB_TODAK_BAKAU && !m.add)
                .expect("a Todak is in the zone");
            w.mobs[kill].hp = w.mobs[kill].def.hp;
            w.mobs[kill].respawn_at = None;
            w.mobs[kill].x = me(&w).x + 1.0;
            w.mobs[kill].y = me(&w).y;
            w.hit_mob(0, kill, 1_000_000);
        }
        assert!(me(&w).active[0].ready, "the trial is ready after its steps");

        teleport(&mut w, npc.x + 1.0, npc.y);
        send(&mut w, &mut s, |q| ClientMsg::Interact {
            seq: q,
            target: NPC_BASE + story::NPC_LARASATI as u32,
        });
        send(&mut w, &mut s, |q| ClientMsg::TurnIn {
            seq: q,
            quest: 3001,
        });
        assert!(me(&w).active.is_empty());
        assert_eq!(me(&w).done, vec![3001]);
        assert!(me(&w).flags.contains(&"trial_1_30"));
        assert!(me(&w)
            .items
            .iter()
            .any(|s| s.id == story::ITEM_TRIAL_LATTICE_30));
        assert!(w.journal().len() >= 1, "the sigil is minted through the ledger");
    }

    #[test]
    fn every_trial_dialogue_fits_one_datagram() {
        for d in story::TRIALS {
            let npc = story::npc(d.giver).unwrap();
            for lines in [d.offer, d.complete, d.progress] {
                let m = ServerMsg::Dialogue {
                    npc: NPC_BASE + d.giver as u32,
                    speaker: npc.name.into(),
                    title: npc.title.into(),
                    lines: lines.iter().map(|s| s.to_string()).collect(),
                    action: 1,
                    quest: d.id,
                    reward: d.name.into(),
                };
                assert!(
                    encode(&m).len() <= MAX_PACKET,
                    "{} dialogue overflows a datagram",
                    d.name
                );
            }
        }
    }

    #[test]
    fn level_gate_blocks_quests_but_explains() {
        let mut w = joined();
        w.players[0].done = vec![1001, 1002]; // quest 1003 needs level 3 or higher to be offered
        teleport(&mut w, 57.0, 30.0);
        let mut s = 0;
        send(&mut w, &mut s, |q| ClientMsg::Interact {
            seq: q,
            target: NPC_BASE + story::NPC_MAHES as u32,
        });
        let m = msgs(&mut w);
        assert!(m.iter().any(|m| matches!(m, ServerMsg::Dialogue { action: 0, lines, .. } if lines[0].contains("not ready"))));
        w.players[0].level = 3;
        send(&mut w, &mut s, |q| ClientMsg::Interact {
            seq: q,
            target: NPC_BASE + story::NPC_MAHES as u32,
        });
        assert!(msgs(&mut w).iter().any(|m| matches!(
            m,
            ServerMsg::Dialogue {
                action: 1,
                quest: 1003,
                ..
            }
        )));
    }

    #[test]
    fn boss_calls_adds_at_sixty_percent_and_enrages_later() {
        let mut w = joined();
        let bi = w.mobs.iter().position(|m| m.def.boss).unwrap();
        let (bx, by) = (w.mobs[bi].x, w.mobs[bi].y);
        w.players[0].level = 10;
        w.players[0].hp = 100_000;
        teleport(&mut w, bx + 6.0, by);
        let pid = me(&w).id;
        w.mobs[bi].target = Some(pid);
        w.mobs[bi].hp = w.mobs[bi].def.hp * 45 / 100;
        let race = w.players[0].race;
        w.mobs[bi].ledger.push(DamageEntry {
            id: pid,
            race,
            damage: 1,
            hits: 1,
            last_tick: w.tick,
        });
        tick_n(&mut w, 3);
        assert_eq!(w.mobs[bi].phase, 1);
        assert_eq!(
            w.mobs.iter().filter(|m| m.add && m.hp > 0).count(),
            w.zone.boss_add_slots
        );
        w.mobs[bi].hp = w.mobs[bi].def.hp * 25 / 100;
        w.players[0].hp = 100_000;
        tick_n(&mut w, 3);
        assert_eq!(w.mobs[bi].phase, 2);
        assert!(w.mobs[bi].enrage_at > w.tick);
    }

    fn pit_boss(w: &World) -> usize {
        w.mobs.iter().position(|m| m.def.pit.is_some()).unwrap()
    }

    #[test]
    fn pit_scaling_counts_active_players_and_never_shrinks() {
        let mut w = World::default();
        w.handle(addr_n(0), hello(1));
        w.handle(addr_n(1), hello(1));
        w.take_outbox();
        let bi = pit_boss(&w);
        let pit = w.mobs[bi].def.pit.unwrap();
        let base = w.mobs[bi].def.hp;
        let (bx, by) = w.mobs[bi].home;
        for p in &mut w.players {
            p.x = bx + 2.0;
            p.y = by;
        }
        assert_eq!(w.mobs[bi].max_hp, base);
        w.hit_mob(0, bi, 50);
        w.hit_mob(1, bi, 50);
        w.mobs[bi].recount_at = 0;
        w.tick();
        assert_eq!(w.mobs[bi].participants, 2);
        let grown = w.mobs[bi].max_hp;
        assert_eq!(grown, base + 2 * pit.hp_per_player, "active players scale it");
        // One leaves the arena: the count drops, but the maximum never falls back mid-life.
        w.players[1].x = bx + pit.arena_radius + 20.0;
        w.mobs[bi].recount_at = 0;
        w.tick();
        assert_eq!(w.mobs[bi].participants, 1);
        assert_eq!(w.mobs[bi].max_hp, grown, "scaling is grow-only");
    }

    #[test]
    fn pit_scales_on_the_first_blow_so_an_alpha_strike_cannot_skip_it() {
        let mut w = World::default();
        w.handle(addr_n(0), hello(1));
        w.handle(addr_n(1), hello(1));
        w.handle(addr_n(2), hello(1));
        w.take_outbox();
        let bi = pit_boss(&w);
        let pit = w.mobs[bi].def.pit.unwrap();
        let base = w.mobs[bi].def.hp;
        let (bx, by) = w.mobs[bi].home;
        for p in &mut w.players {
            p.x = bx + 2.0;
            p.y = by;
        }
        w.hit_mob(0, bi, 10);
        assert_eq!(
            w.mobs[bi].max_hp,
            base + pit.hp_per_player,
            "a new contributor scales the spawn before the once-a-second tick"
        );
        w.hit_mob(1, bi, 10);
        w.hit_mob(2, bi, 10);
        assert_eq!(w.mobs[bi].max_hp, base + 3 * pit.hp_per_player);
        assert!(w.mobs[bi].hp > base, "the gain is added to the live pool");
        // A repeat blow from a known contributor is just damage.
        let before = w.mobs[bi].max_hp;
        w.hit_mob(0, bi, 10);
        assert_eq!(w.mobs[bi].max_hp, before);
    }

    #[test]
    fn pit_regeneration_outheals_a_group_below_min_group() {
        let mut w = joined();
        let bi = pit_boss(&w);
        let pit = w.mobs[bi].def.pit.unwrap();
        let (bx, by) = w.mobs[bi].home;
        w.players[0].x = bx + 2.0;
        w.players[0].y = by;
        w.hit_mob(0, bi, 50);
        w.mobs[bi].hp = 1_000;
        w.mobs[bi].recount_at = 0;
        w.tick();
        assert!(w.mobs[bi].participants < pit.min_group);
        assert!(
            w.mobs[bi].hp >= 1_000 + w.mobs[bi].max_hp * 250 / 10_000,
            "under-manned regen is 3%/s: {}",
            w.mobs[bi].hp
        );
    }

    #[test]
    fn pit_ledger_records_damage_hits_and_people() {
        let mut w = joined();
        let bi = pit_boss(&w);
        let (bx, by) = w.mobs[bi].home;
        w.players[0].x = bx + 2.0;
        w.players[0].y = by;
        w.hit_mob(0, bi, 700);
        w.hit_mob(0, bi, 300);
        let e = w.mobs[bi].ledger[0];
        assert_eq!((e.damage, e.hits), (1_000, 2));
        assert_eq!(
            w.mobs[bi].race_damage[race_slot(w.players[0].race)],
            1_000
        );
    }

    #[test]
    fn pit_rejects_blows_from_outside_the_arena() {
        let mut w = joined();
        let bi = pit_boss(&w);
        let pit = w.mobs[bi].def.pit.unwrap();
        let (bx, by) = w.mobs[bi].home;
        w.players[0].x = bx + pit.arena_radius + 9.0;
        w.players[0].y = by;
        let hp = w.mobs[bi].hp;
        w.hit_mob(0, bi, 100);
        assert_eq!(w.mobs[bi].hp, hp, "no damage from beyond the arena");
        assert!(w.mobs[bi].ledger.is_empty());
        assert!(msgs(&mut w)
            .iter()
            .any(|m| matches!(m, ServerMsg::Notice { kind: 4, .. })));
    }

    #[test]
    fn pit_evade_clears_the_ledger_and_restores_the_base_maximum() {
        let mut w = joined();
        let bi = pit_boss(&w);
        let base = w.mobs[bi].def.hp;
        let (bx, by) = w.mobs[bi].home;
        w.players[0].x = bx + 1.0;
        w.players[0].y = by;
        w.hit_mob(0, bi, 100);
        w.mobs[bi].recount_at = 0;
        w.tick();
        assert!(w.mobs[bi].max_hp > base);
        teleport(&mut w, bx + 90.0, by);
        w.mobs[bi].target = None;
        w.mobs[bi].x = bx;
        w.mobs[bi].y = by;
        tick_n(&mut w, 3);
        assert_eq!(w.mobs[bi].max_hp, base);
        assert_eq!(w.mobs[bi].hp, base);
        assert!(w.mobs[bi].ledger.is_empty());
        assert_eq!(w.mobs[bi].participants, 0);
    }

    #[test]
    fn pit_loot_pays_qualified_shares_only_and_every_qualifier_gets_a_consolation() {
        let mut w = World::default();
        w.handle(addr_n(0), hello(1));
        w.handle(addr_n(1), hello(1));
        w.take_outbox();
        let bi = pit_boss(&w);
        let (bx, by) = w.mobs[bi].home;
        w.players[0].x = bx + 1.0;
        w.players[0].y = by;
        w.players[1].x = bx + 2.0;
        w.players[1].y = by;
        let (p0, p1) = (w.players[0].id, w.players[1].id);
        let race = w.players[0].race;
        w.mobs[bi].ledger.push(DamageEntry {
            id: p0,
            race,
            damage: 9_999,
            hits: 50,
            last_tick: w.tick,
        });
        w.mobs[bi].ledger.push(DamageEntry {
            id: p1,
            race,
            damage: 1,
            hits: 1,
            last_tick: w.tick,
        });
        w.mobs[bi].race_damage[race_slot(race)] = 10_000;
        w.mobs[bi].hp = 1;
        let before0 = w.players[0].items.len();
        let before1 = w.players[1].items.len();
        w.hit_mob(0, bi, 1);
        assert!(w.players[0].items.len() > before0);
        assert_eq!(
            w.players[1].items.len(),
            before1,
            "1/10000 is below the 0.5% share floor"
        );
        assert!(
            w.players[0]
                .items
                .iter()
                .any(|s| s.id == story::MUSTIKA_GRAIN),
            "every qualifier gets the consolation grain"
        );
    }

    #[test]
    fn pit_bad_luck_resets_on_the_guaranteed_rare() {
        let mut w = joined();
        let bi = pit_boss(&w);
        let pit = w.mobs[bi].def.pit.unwrap();
        let (bx, by) = w.mobs[bi].home;
        w.players[0].x = bx + 1.0;
        w.players[0].y = by;
        w.players[0].pit_luck = pit.bad_luck_kills as u16 - 1;
        // The first blow registers the contributor and scales the spawn; only then can a 1 HP finish kill it.
        w.hit_mob(0, bi, 1);
        w.mobs[bi].hp = 1;
        w.hit_mob(0, bi, 1);
        assert_eq!(w.players[0].pit_luck, 0, "the fifth unlucky kill pays out");
    }

    #[test]
    fn boss_kill_credits_everyone_who_hurt_it_and_clears_the_adds() {
        let mut w = World::default();
        w.handle(addr_n(0), hello(1));
        w.handle(addr_n(1), hello(1));
        w.take_outbox();
        for p in &mut w.players {
            p.active.push(quest::begin(story::quest(1006).unwrap()));
            p.level = 10;
        }
        let bi = w.mobs.iter().position(|m| m.def.boss).unwrap();
        w.mobs[bi].ledger = w
            .players
            .iter()
            .map(|p| DamageEntry {
                id: p.id,
                race: p.race,
                damage: 1,
                hits: 1,
                last_tick: w.tick,
            })
            .collect();
        w.mobs[bi].hp = 1;
        for a in w.mobs.iter_mut().filter(|a| a.add) {
            a.hp = 50;
        }
        let (bx, by) = (w.mobs[bi].x, w.mobs[bi].y);
        w.players[0].x = bx + 3.0;
        w.players[0].y = by;
        w.hit_mob(0, bi, 10);
        assert!(
            w.players[0].active[0].ready && w.players[1].active[0].ready,
            "both attackers get quest credit"
        );
        assert!(w.mobs.iter().filter(|m| m.add).all(|m| m.hp == 0));
    }

    #[test]
    fn mobs_respawn_after_their_timer() {
        let mut w = joined();
        let mi = mob_idx(&w, content::MOB_LAGOON_SKITTER);
        w.hit_mob(0, mi, 10_000);
        assert_eq!(w.mobs[mi].hp, 0);
        tick_n(
            &mut w,
            content::zone::mob_def(content::MOB_LAGOON_SKITTER)
                .unwrap()
                .respawn_secs as u64
                * TICK_HZ
                + 2,
        );
        assert!(w.mobs[mi].hp > 0);
    }

    #[test]
    fn snapshot_with_view_caps_fits_one_packet() {
        let mut w = World::default();
        for n in 0..40u16 {
            w.handle(addr_n(n), hello(1));
        }
        w.take_outbox();
        for m in w.mobs.iter_mut().take(60) {
            m.x = 2.0;
            m.y = 2.0;
            m.hp = m.def.hp;
        }
        w.tick();
        let msg = w.snapshot_for(0);
        let len = encode(&msg).len();
        assert!(len <= MAX_PACKET, "{len} bytes");
        if let ServerMsg::Snapshot { players: mut players, mobs: mut mobs, .. } = msg {
            assert_eq!(players.len(), VIEW_PLAYERS);
            assert_eq!(
                mobs.len(),
                VIEW_MOBS - VIEW_FX,
                "six slots stay free for turrets and zones"
            );
        }
    }

    #[test]
    fn snapshot_is_trimmed_to_one_datagram() {
        // Worst case seen at 1000 bots: the player joined this tick (self inserted, 19 entries) and every mob slot,
        // turrets and zones included, is full.
        let player = |id: u32| PlayerState {
            id,
            x: 0.0,
            y: 0.0,
            hp: 1,
            max_hp: 1,
            level: 1,
            class: 1,
            look: [0; 7],
            app: [0; 7],
        };
        let mob = |id: u32| MobState {
            id,
            x: 0.0,
            y: 0.0,
            hp: 1,
            max_hp: 1,
            kind: 1,
            state: 0,
        };
        let mut players: Vec<PlayerState> = (1..=19).map(player).collect();
        let mut mobs: Vec<MobState> = (1..=VIEW_MOBS as u32).map(mob).collect();
        assert!(encode(&ServerMsg::Snapshot { tick: 0, players: players.clone(), mobs: mobs.clone() }).len() > MAX_PACKET);
        fit_snapshot(&mut players, &mut mobs);
        let len = encode(&ServerMsg::Snapshot { tick: 0, players: players.clone(), mobs }).len();
        assert!(len <= MAX_PACKET, "{len} bytes");
        assert_eq!(players[0].id, 1, "the player themselves is never dropped");
    }

    #[test]
    fn every_story_text_fits_one_datagram() {
        let big = |lines: &[&str], extra: &str| {
            let m = ServerMsg::Dialogue {
                npc: 1,
                speaker: "Nakhoda Anggasena".into(),
                title: "Harbormaster of Whisper Pier".into(),
                lines: strings(lines),
                action: 2,
                quest: 1,
                reward: format!("Reward: {extra}, 9999 XP"),
            };
            encode(&m).len()
        };
        for q in story::QUESTS {
            for lines in [q.offer, q.progress, q.complete] {
                assert!(
                    big(lines, "Tarumanagara Crystal Vest") <= MAX_PACKET - 100,
                    "{} too long",
                    q.name
                );
            }
        }
        for n in story::NPCS {
            for (_, lines) in n.talk {
                assert!(big(lines, "x") <= MAX_PACKET - 100, "{} too long", n.name);
            }
        }
    }

    #[test]
    fn zone_info_and_npc_list_fit_one_datagram() {
        let mut w = joined();
        w.send_world_info(0);
        for m in msgs(&mut w) {
            assert!(
                encode(&m).len() <= MAX_PACKET,
                "{:?}",
                std::mem::discriminant(&m)
            );
        }
    }

    /// Plays a whole starter line through the real rules, grinding only when a level gate demands it.
    fn play_line(race: Race, class: u16) {
        let zone_def = zone::zone_for_race(race);
        let mut w = World::new(zone_def);
        w.handle(addr(), hello(class));
        w.take_outbox();
        let mut s = 0u32;
        let mut grind_kills = 0u32;
        let kill = |w: &mut World, kind: u16| {
            let idx = w
                .mobs
                .iter()
                .position(|m| m.kind == kind && !m.add && !m.wave)
                .expect("mob kind exists");
            w.mobs[idx].hp = w.mobs[idx].def.hp;
            w.mobs[idx].respawn_at = None;
            w.mobs[idx].x = w.players[0].x + 1.0;
            w.mobs[idx].y = w.players[0].y;
            w.hit_mob(0, idx, 1_000_000);
        };
        let grind_kinds: Vec<u16> = zone_def.clusters.iter().map(|c| c.kind).collect();
        let mut played = 0u32;
        for q in story::QUESTS.iter().filter(|q| q.race == race) {
            // The last step of each line is a world-boss group kill: a solo bot cannot stand in the pit, so the
            // line ends at 5/6 here and the 40-bot pit run covers the kill (owner decision, see docs/PROGRESS.md).
            let needs_pit = q.steps.iter().any(|s| match s.step {
                story::Step::Kill { mob, .. } => {
                    zone::mob_def(mob).is_some_and(|d| d.pit.is_some())
                }
                _ => false,
            });
            if needs_pit {
                assert_eq!(played, 5, "only the group kill remains for {}", q.name);
                assert!(
                    grind_kills < 150,
                    "too much grinding needed: {grind_kills} extra kills"
                );
                return;
            }
            // Level gate: kill the hardest ordinary mob of the zone that still gives XP.
            while me(&w).level + 1 < q.level {
                let lvl = me(&w).level;
                let kind = grind_kinds
                    .iter()
                    .filter_map(|&k| zone::mob_def(k))
                    .filter(|m| m.level <= lvl + 3)
                    .max_by_key(|m| m.level)
                    .unwrap()
                    .id;
                kill(&mut w, kind);
                grind_kills += 1;
                assert!(
                    grind_kills < 400,
                    "stuck below level {} at quest {}",
                    q.level,
                    q.name
                );
            }
            let giver = story::npc(q.giver).unwrap();
            teleport(&mut w, giver.x + 1.0, giver.y);
            w.players[0].hp = w.players[0].max_hp();
            send(&mut w, &mut s, |n| ClientMsg::Interact {
                seq: n,
                target: NPC_BASE + q.giver as u32,
            });
            send(&mut w, &mut s, |n| ClientMsg::Accept {
                seq: n,
                quest: q.id,
            });
            assert!(
                me(&w).active.iter().any(|a| a.quest == q.id),
                "could not accept {}",
                q.name
            );
            for (si, step) in q.steps.iter().enumerate() {
                match step.step {
                    story::Step::Kill { mob, count } => {
                        for _ in 0..count {
                            kill(&mut w, mob);
                        }
                    }
                    story::Step::Collect { mob, .. } => {
                        let mut n = 0;
                        while !me(&w)
                            .active
                            .iter()
                            .any(|a| a.quest == q.id && (a.ready || a.step as usize > si))
                        {
                            kill(&mut w, mob);
                            n += 1;
                            assert!(n < 200, "drop never came for {}", q.name);
                        }
                    }
                    story::Step::Channel { node, secs } => {
                        let nd = story::NODES.iter().find(|x| x.id == node).unwrap();
                        // A sensible player clears the area first: damage would break the channel.
                        for m in w
                            .mobs
                            .iter_mut()
                            .filter(|m| dist(m.x, m.y, nd.x, nd.y) < 25.0)
                        {
                            m.hp = 0;
                            m.respawn_at = Some(u64::MAX);
                        }
                        teleport(&mut w, nd.x + 1.0, nd.y);
                        send(&mut w, &mut s, |n| ClientMsg::Interact {
                            seq: n,
                            target: NODE_BASE + node as u32,
                        });
                        tick_n(&mut w, secs as u64 * TICK_HZ + 3);
                        w.players[0].hp = w.players[0].max_hp(); // the wave may bite while we tick
                    }
                    story::Step::Reach { x, y, .. } => {
                        teleport(&mut w, x, y);
                        tick_n(&mut w, 6);
                    }
                    story::Step::Run { points, .. } => {
                        for p in points {
                            teleport(&mut w, p.0, p.1);
                            tick_n(&mut w, 6);
                        }
                    }
                    story::Step::Cast { skill, count } => {
                        for _ in 0..count {
                            cast_at(&mut w, &mut s, skill, 0);
                            tick_n(&mut w, 3);
                            w.players[0].cooldowns = [0; 16];
                            w.players[0].resource = w.players[0].max_fp();
                        }
                    }
                }
            }
            assert!(
                me(&w).active.iter().any(|a| a.quest == q.id && a.ready),
                "{} not ready after its steps",
                q.name
            );
            let to = story::npc(q.turn_in).unwrap();
            teleport(&mut w, to.x + 1.0, to.y);
            send(&mut w, &mut s, |n| ClientMsg::Interact {
                seq: n,
                target: NPC_BASE + q.turn_in as u32,
            });
            if q.choices.is_empty() {
                send(&mut w, &mut s, |n| ClientMsg::TurnIn {
                    seq: n,
                    quest: q.id,
                });
            } else {
                send(&mut w, &mut s, |n| ClientMsg::TurnIn {
                    seq: n,
                    quest: q.id,
                });
                assert!(
                    !me(&w).done.contains(&q.id),
                    "a choice quest must not complete without a choice"
                );
                send(&mut w, &mut s, |n| ClientMsg::Choose {
                    seq: n,
                    quest: q.id,
                    choice: 1,
                });
            }
            assert!(me(&w).done.contains(&q.id), "could not turn in {}", q.name);
            played += 1;
        }
        let last = story::QUESTS
            .iter()
            .filter(|q| q.race == race)
            .last()
            .unwrap();
        assert!(me(&w).flags.contains(&last.flag));
        assert!(me(&w).level >= 9, "level {} at the end", me(&w).level);
        assert!(
            grind_kills < 150,
            "too much grinding needed: {grind_kills} extra kills"
        );
    }

    #[test]
    fn full_atlantean_line_is_completable_in_order_without_absurd_grinding() {
        play_line(Race::Atlantean, 1);
    }

    #[test]
    fn full_garudhar_line_is_completable_in_order_without_absurd_grinding() {
        play_line(Race::Garudhar, 4);
    }

    // ---- Garudhar zone and class skills ------------------------------------------------

    fn garudhar(class: u16) -> World {
        let mut w = World::new(&zone::ASH_PEAK);
        w.handle(addr(), hello(class));
        w.take_outbox();
        w
    }

    fn mob_of(w: &World, kind: u16) -> usize {
        w.mobs
            .iter()
            .position(|m| m.kind == kind && !m.add && !m.wave)
            .unwrap()
    }

    fn place_mob(w: &mut World, kind: u16, dx: f32, dy: f32) -> usize {
        let mi = mob_of(w, kind);
        w.mobs[mi].x = w.players[0].x + dx;
        w.mobs[mi].y = w.players[0].y + dy;
        w.mobs[mi].hp = w.mobs[mi].def.hp;
        w.mobs[mi].target = None;
        mi
    }

    fn cast_at(w: &mut World, s: &mut u32, skill: u16, target: u32) {
        send(w, s, |n| ClientMsg::Cast {
            seq: n,
            skill,
            target,
        });
    }

    #[test]
    fn zones_reject_the_wrong_race_and_route_by_class() {
        let mut atl = World::default();
        assert!(
            atl.handle(addr(), hello(4)).is_none(),
            "a Garudhar class does not enter Kemuning Reach"
        );
        let mut gar = World::new(&zone::ASH_PEAK);
        assert!(gar.handle(addr(), hello(1)).is_none());
        assert!(matches!(
            gar.handle(addr(), hello(5)),
            Some(ServerMsg::Welcome { .. })
        ));
        assert_eq!((gar.players[0].x, gar.players[0].y), zone::ASH_PEAK.spawn);
        let info = msgs(&mut gar);
        assert!(info
            .iter()
            .any(|m| matches!(m, ServerMsg::Zone { name, .. } if name == "Ash Peak Reach")));
        assert!(info
            .iter()
            .any(|m| matches!(m, ServerMsg::Npcs { npcs, .. } if npcs.len() == 7)));
    }

    #[test]
    fn npcs_of_another_zone_cannot_be_talked_to() {
        let mut w = garudhar(4);
        teleport(&mut w, -3.0, 5.0); // where Atlantean Adhisti would stand
        let mut s = 0;
        send(&mut w, &mut s, |q| ClientMsg::Interact {
            seq: q,
            target: NPC_BASE + story::NPC_ADHISTI as u32,
        });
        assert!(!msgs(&mut w)
            .iter()
            .any(|m| matches!(m, ServerMsg::Dialogue { .. })));
    }

    #[test]
    fn ridge_run_times_out_and_resets() {
        let mut w = garudhar(4);
        w.players[0].level = 2;
        w.players[0]
            .active
            .push(quest::begin(story::quest(2002).unwrap()));
        let content::story::Step::Run { points, secs } = story::quest(2002).unwrap().steps[0].step
        else {
            panic!()
        };
        teleport(&mut w, points[0].0, points[0].1);
        tick_n(&mut w, 6);
        assert_eq!(me(&w).active[0].progress, 1);
        w.tick += secs as u64 * TICK_HZ + 10; // the clock runs out
        w.players[0].last_seen = w.tick;
        teleport(&mut w, points[1].0, points[1].1);
        tick_n(&mut w, 6);
        assert_eq!(me(&w).active[0].progress, 0, "too slow resets");
        assert!(msgs(&mut w).iter().any(
            |m| matches!(m, ServerMsg::Notice { kind: 4, text } if text.contains("Too slow"))
        ));
    }

    #[test]
    fn cold_hearth_wakes_the_wave_that_hunts_the_channeller() {
        let mut w = garudhar(4);
        w.players[0].level = 4;
        w.players[0].done = vec![2001, 2002];
        w.players[0]
            .active
            .push(quest::begin(story::quest(2003).unwrap()));
        for m in w
            .mobs
            .iter_mut()
            .filter(|m| dist(m.x, m.y, 54.0, 42.0) < 25.0)
        {
            m.hp = 0;
            m.respawn_at = Some(u64::MAX);
        }
        teleport(&mut w, 55.0, 42.0);
        w.players[0].hp = 10_000;
        w.players[0].resource = 100;
        let mut s = 0;
        send(&mut w, &mut s, |q| ClientMsg::Interact {
            seq: q,
            target: NODE_BASE + story::NODE_COLD_HEARTH as u32,
        });
        assert!(
            w.mobs.iter().filter(|m| m.wave).all(|m| m.hp == 0),
            "dormant until the channel ends"
        );
        tick_n(&mut w, 5 * TICK_HZ + 3);
        let awake: Vec<_> = w.mobs.iter().filter(|m| m.wave && m.hp > 0).collect();
        assert_eq!(awake.len(), w.zone.wave_slots);
        assert!(awake.iter().all(|m| m.target == Some(me(&w).id)));
        assert_eq!(me(&w).active[0].step, 1, "now the kill step");
    }

    #[test]
    fn refugee_strand_needs_a_valid_choice_and_each_pays_differently() {
        for (choice, item, flag) in [
            (0u8, story::ITEM_HONOR_TOKEN, "strand_buried"),
            (1u8, story::ITEM_SALVAGE_POUCH, "strand_salvaged"),
        ] {
            let mut w = garudhar(4);
            w.players[0].level = 6;
            w.players[0].done = vec![2001, 2002, 2003];
            let mut st = quest::begin(story::quest(2004).unwrap());
            st.ready = true;
            w.players[0].active.push(st);
            teleport(&mut w, 67.0, -54.0);
            let mut s = 0;
            send(&mut w, &mut s, |q| ClientMsg::Interact {
                seq: q,
                target: NPC_BASE + story::NPC_JAYANTI as u32,
            });
            let m = msgs(&mut w);
            assert!(m.iter().any(|m| matches!(m, ServerMsg::Dialogue { action: 3, reward, .. } if reward == "Bury the dead|Take the salvage")));
            send(&mut w, &mut s, |q| ClientMsg::TurnIn {
                seq: q,
                quest: 2004,
            });
            assert!(
                !me(&w).done.contains(&2004),
                "plain TurnIn is refused for a choice"
            );
            send(&mut w, &mut s, |q| ClientMsg::Choose {
                seq: q,
                quest: 2004,
                choice: 9,
            });
            assert!(
                !me(&w).done.contains(&2004),
                "out-of-range choice is refused"
            );
            send(&mut w, &mut s, |q| ClientMsg::Choose {
                seq: q,
                quest: 2004,
                choice,
            });
            assert!(me(&w).done.contains(&2004));
            assert!(me(&w).items.iter().any(|s| s.id == item));
            assert!(me(&w).flags.contains(&flag) && me(&w).flags.contains(&"strand_choice"));
        }
    }

    #[test]
    fn duel_opponents_cannot_kill_and_duel_quest_completes() {
        let mut w = garudhar(4);
        w.players[0].level = 8;
        w.players[0].hp = 40;
        let di = mob_of(&w, content::MOB_REBEL_DUELIST);
        let id = w.mobs[di].id;
        w.mobs[di].x = me(&w).x + 1.0;
        w.mobs[di].y = me(&w).y;
        w.mobs[di].target = Some(me(&w).id);
        tick_n(&mut w, 400);
        assert!(me(&w).alive(), "the duelist never kills");
        assert!(me(&w).hp >= 1);
        assert_eq!(w.mobs[di].id, id);
    }

    #[test]
    fn colossus_pit_pulse_hurts_off_platform_and_spares_on_platform() {
        let mut w = garudhar(4);
        let bi = w
            .mobs
            .iter()
            .position(|m| m.kind == content::MOB_SLAG_COLOSSUS)
            .unwrap();
        let (bx, by) = (w.mobs[bi].x, w.mobs[bi].y);
        w.handle(addr_n(1), hello(5));
        w.take_outbox();
        w.players[0].level = 10;
        w.players[1].level = 10;
        w.players[0].hp = w.players[0].max_hp();
        w.players[1].hp = w.players[1].max_hp();
        let (px, py, pr) = w.zone.safe_platforms[0];
        w.players[0].x = px;
        w.players[0].y = py; // on stone
        w.players[1].x = bx + 15.0;
        w.players[1].y = by + 10.0; // on slag
        assert!(w.zone.safe_platforms.iter().all(|&(sx, sy, r)| dist(
            bx + 15.0,
            by + 10.0,
            sx,
            sy
        ) > r));
        let _ = pr;
        w.mobs[bi].pulse_at = w.tick + 2;
        w.pit_pulse(bi, w.tick + 5); // the pulse lands
        assert_eq!(w.players[0].hp, w.players[0].max_hp(), "platform protects");
        assert!(w.players[1].hp < w.players[1].max_hp(), "slag burns");
    }

    #[test]
    fn rail_and_spark_classes_still_work_in_ash_peak() {
        let mut w = garudhar(6);
        let mut s = 0;
        let mi = place_mob(&mut w, content::MOB_CINDER_HARE, 8.0, 0.0);
        let id = w.mobs[mi].id;
        cast_at(&mut w, &mut s, 301, id);
        assert!(w.mobs[mi].hp < w.mobs[mi].def.hp, "Spark Dart reaches 8 m");
    }

    #[test]
    fn flame_cut_burns_over_time() {
        let mut w = garudhar(4);
        let mut s = 0;
        let mi = place_mob(&mut w, content::MOB_ASH_STRIDER, 2.0, 0.0);
        let id = w.mobs[mi].id;
        cast_at(&mut w, &mut s, 101, id);
        let after_hit = w.mobs[mi].hp;
        assert!(w.mobs[mi].burn.is_some());
        w.mobs[mi].target = None;
        tick_n(&mut w, 3 * TICK_HZ + 2);
        assert!(
            w.mobs[mi].hp < after_hit,
            "burn ticked: {} -> {}",
            after_hit,
            w.mobs[mi].hp
        );
    }

    #[test]
    fn oathstrike_dashes_to_the_target_and_hits_hard() {
        let mut w = garudhar(4);
        w.players[0].level = 4;
        let mut s = 0;
        let mi = place_mob(&mut w, content::MOB_ASH_STRIDER, 5.0, 0.0);
        let id = w.mobs[mi].id;
        let x0 = me(&w).x;
        cast_at(&mut w, &mut s, 103, id);
        assert!(w.mobs[mi].hp < w.mobs[mi].def.hp);
        assert!(me(&w).x > x0 + 2.0, "dashed forward");
        assert!(dist(me(&w).x, me(&w).y, w.mobs[mi].x, w.mobs[mi].y) < 2.0);
    }

    #[test]
    fn pyre_cleave_hits_a_cone_and_not_what_is_behind() {
        let mut w = garudhar(4);
        w.players[0].level = 8;
        let mut s = 0;
        let a = place_mob(&mut w, content::MOB_ASH_STRIDER, 3.0, 0.0);
        let b = w
            .mobs
            .iter()
            .position(|m| m.kind == content::MOB_CINDER_HARE && !m.add)
            .unwrap();
        w.mobs[b].x = me(&w).x + 3.0;
        w.mobs[b].y = me(&w).y + 1.0;
        w.mobs[b].hp = w.mobs[b].def.hp;
        let behind = w
            .mobs
            .iter()
            .position(|m| m.kind == content::MOB_SLAG_IMP && !m.add && !m.wave)
            .unwrap();
        w.mobs[behind].x = me(&w).x - 3.0;
        w.mobs[behind].y = me(&w).y;
        w.mobs[behind].hp = w.mobs[behind].def.hp;
        let id = w.mobs[a].id;
        cast_at(&mut w, &mut s, 102, id);
        assert!(w.mobs[a].hp < w.mobs[a].def.hp && w.mobs[b].hp < w.mobs[b].def.hp);
        assert_eq!(
            w.mobs[behind].hp, w.mobs[behind].def.hp,
            "behind the caster is outside the cone"
        );
    }

    #[test]
    fn glide_makes_the_windrider_faster() {
        let mut w = garudhar(5);
        w.players[0].level = 30;
        w.players[0].job_tier = 2;
        let mut s = 0;
        send(&mut w, &mut s, |q| ClientMsg::Input {
            seq: q,
            dir_x: 1.0,
            dir_y: 0.0,
        });
        tick_n(&mut w, 20);
        let plain = me(&w).x - w.zone.spawn.0;
        teleport(&mut w, 0.0, 0.0);
        cast_at(&mut w, &mut s, 5008, 0);
        tick_n(&mut w, 20);
        assert!(
            me(&w).x > plain * 1.5,
            "glide {} vs walk {}",
            me(&w).x,
            plain
        );
    }

    #[test]
    fn ember_ward_and_storm_burn_everything_inside() {
        let mut w = garudhar(6);
        w.players[0].level = 8;
        let mut s = 0;
        let a = place_mob(&mut w, content::MOB_ASH_STRIDER, 10.0, 0.0);
        let b = w
            .mobs
            .iter()
            .position(|m| m.kind == content::MOB_CINDER_HARE && !m.add)
            .unwrap();
        w.mobs[b].x = w.mobs[a].x + 2.0;
        w.mobs[b].y = w.mobs[a].y;
        w.mobs[b].hp = w.mobs[b].def.hp;
        w.mobs[b].home = (w.mobs[b].x, w.mobs[b].y);
        w.mobs[b].target = None;
        let id = w.mobs[a].id;
        w.mobs[a].home = (w.mobs[a].x, w.mobs[a].y);
        w.mobs[a].target = None;
        cast_at(&mut w, &mut s, 302, id);
        assert_eq!(w.fx.len(), 1);
        tick_n(&mut w, 3 * TICK_HZ + 2);
        assert!(
            w.mobs[a].hp < w.mobs[a].def.hp && w.mobs[b].hp < w.mobs[b].def.hp,
            "both inside the bloom"
        );
        tick_n(&mut w, 3 * TICK_HZ);
        assert!(w.fx.is_empty(), "the bloom ends after 5 s");
    }

    #[test]
    fn lattice_gunner_turret_shoots_and_is_limited_to_one() {
        let mut w = joined_class(1);
        w.players[0].level = 30;
        w.players[0].job_tier = 2;
        let mut s = 0;
        let mi = place_mob_atl(&mut w, content::MOB_LAGOON_SKITTER, 5.0, 0.0);
        w.mobs[mi].target = None;
        cast_at(&mut w, &mut s, 1008, 0);
        assert_eq!(w.turrets.len(), 1);
        w.players[0].cooldowns[8] = 0;
        w.players[0].resource = 100;
        cast_at(&mut w, &mut s, 1008, 0);
        assert_eq!(w.turrets.len(), 1, "recast replaces");
        tick_n(&mut w, 4 * TICK_HZ);
        assert!(
            w.mobs[mi].hp < w.mobs[mi].def.hp,
            "the turret fired at the Yuyu"
        );
        tick_n(&mut w, 31 * TICK_HZ);
        assert!(w.turrets.is_empty(), "turret expires after 30 s");
    }

    #[test]
    fn field_repair_heals_and_breaks_when_the_engineer_moves() {
        let mut w = joined_class(2);
        w.players[0].level = 30;
        w.players[0].job_tier = 2;
        w.players[0].hp = 20;
        let mut s = 0;
        let myid = w.players[0].id;
        cast_at(&mut w, &mut s, 2007, myid);
        assert!(w.players[0].repair.is_some());
        tick_n(&mut w, 2 * TICK_HZ + 1);
        assert!(me(&w).hp > 20, "healed");
        let h = me(&w).hp;
        w.players[0].x += 5.0; // walks away from the cast point
        tick_n(&mut w, 2 * TICK_HZ);
        assert!(w.players[0].repair.is_none());
        assert!(me(&w).hp <= h + 10, "no more repair after moving");
    }

    #[test]
    fn binding_sigil_freezes_a_weak_mob_but_not_a_boss() {
        let mut w = joined_class(2);
        w.players[0].level = 30;
        w.players[0].job_tier = 2;
        let mut s = 0;
        let mi = place_mob_atl(&mut w, content::MOB_LAGOON_SKITTER, 4.0, 0.0);
        let id = w.mobs[mi].id;
        cast_at(&mut w, &mut s, 2009, id);
        assert!(w.mobs[mi].tether_until > w.tick);
        let hp0 = me(&w).hp;
        tick_n(&mut w, 3 * TICK_HZ);
        assert_eq!(me(&w).hp, hp0, "the tethered mob does nothing");
        let bi = w.mobs.iter().position(|m| m.def.boss).unwrap();
        w.mobs[bi].x = me(&w).x + 5.0;
        w.mobs[bi].y = me(&w).y;
        w.players[0].cooldowns[9] = 0;
        w.players[0].resource = 100;
        let bid = w.mobs[bi].id;
        cast_at(&mut w, &mut s, 2009, bid);
        assert_eq!(w.mobs[bi].tether_until, 0, "bosses resist");
    }

    #[test]
    fn crystal_guard_absorbs_then_breaks() {
        let mut w = joined_class(3);
        w.players[0].level = 30;
        w.players[0].job_tier = 2;
        w.players[0].hp = w.players[0].max_hp();
        let mut s = 0;
        cast_at(&mut w, &mut s, 3007, 0);
        let max = me(&w).max_hp();
        w.damage_player(0, 20, 1_000_001);
        assert_eq!(me(&w).hp, max, "shield soaked it");
        w.damage_player(0, max, 1_000_001);
        assert!(me(&w).hp < max, "damage beyond the shield lands");
    }

    #[test]
    fn taunt_pulse_pulls_mobs_onto_the_caster() {
        let mut w = World::default();
        w.handle(addr_n(0), hello(3));
        w.handle(addr_n(1), hello(1));
        w.take_outbox();
        w.players[0].level = 30;
        w.players[0].job_tier = 2;
        w.players[0].x = 0.0;
        w.players[0].y = 0.0;
        w.players[1].x = 3.0;
        w.players[1].y = 0.0;
        let mi = mob_idx(&w, content::MOB_LAGOON_SKITTER);
        w.mobs[mi].x = 2.0;
        w.mobs[mi].y = 0.0;
        w.mobs[mi].target = Some(w.players[1].id); // chasing the gunner
        let mut s = 0;
        w.handle(
            addr_n(0),
            ClientMsg::Cast {
                seq: {
                    s += 1;
                    s
                },
                skill: 3008,
                target: 0,
            },
        );
        w.tick();
        assert_eq!(
            w.mobs[mi].target,
            Some(w.players[0].id),
            "the Warden holds aggro"
        );
    }

    #[test]
    fn bulwark_link_shares_an_allys_damage() {
        let mut w = World::default();
        w.handle(addr_n(0), hello(3));
        w.handle(addr_n(1), hello(1));
        w.take_outbox();
        w.players[0].level = 30;
        w.players[0].job_tier = 2;
        w.players[0].hp = w.players[0].max_hp();
        w.players[0].x = 0.0;
        w.players[1].x = 4.0;
        let ally = w.players[1].id;
        let (tank_hp, ally_hp) = (w.players[0].hp, w.players[1].hp);
        let mut s = 0;
        w.handle(
            addr_n(0),
            ClientMsg::Cast {
                seq: {
                    s += 1;
                    s
                },
                skill: 3009,
                target: ally,
            },
        );
        assert!(w.players[1].link.is_some());
        w.damage_player(1, 100, 1_000_001);
        assert_eq!(w.players[1].hp, ally_hp.saturating_sub(70));
        assert_eq!(w.players[0].hp, tank_hp - 30, "the Warden took 30%");
    }

    #[test]
    fn turrets_and_zones_ride_in_snapshots_without_breaking_the_cap() {
        let mut w = joined_class(1);
        w.players[0].level = 30;
        w.players[0].job_tier = 2;
        let mut s = 0;
        cast_at(&mut w, &mut s, 1008, 0);
        let snap = w.snapshot_for(0);
        if let ServerMsg::Snapshot { mobs, .. } = &snap {
            assert!(mobs.iter().any(|m| m.kind == KIND_TURRET));
        } else {
            panic!("snapshot expected");
        }
        assert!(encode(&snap).len() <= MAX_PACKET);
    }

    #[test]
    fn wave_two_attacks_need_level_27_and_rank_two_in_every_starter() {
        let mut w = joined();
        let mi = place_mob(&mut w, content::MOB_LAGOON_SKITTER, 5.0, 0.0);
        let id = w.mobs[mi].id;
        let mut s = 0;
        w.players[0].level = 27;
        w.players[0].skill_uses[1] = 29; // rank 1
        w.players[0].skill_uses[2] = 30; // rank 2
        w.players[0].skill_uses[3] = 30; // rank 2
        cast_at(&mut w, &mut s, 204, id);
        assert_eq!(w.mobs[mi].hp, w.mobs[mi].def.hp, "one starter is short");
        assert_eq!(me(&w).cooldowns[4], 0, "a refused cast takes no cooldown");
        w.players[0].skill_uses[1] = 30;
        cast_at(&mut w, &mut s, 204, id);
        assert!(w.mobs[mi].hp < w.mobs[mi].def.hp, "all three at rank 2");
        assert!(me(&w).cooldowns[4] > w.tick);
    }

    #[test]
    fn wave_two_still_waits_for_level_27() {
        let mut w = joined();
        let mi = place_mob(&mut w, content::MOB_LAGOON_SKITTER, 5.0, 0.0);
        let id = w.mobs[mi].id;
        w.players[0].level = 26;
        w.players[0].skill_uses = [0, 30, 30, 30, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        let mut s = 0;
        cast_at(&mut w, &mut s, 204, id);
        assert_eq!(w.mobs[mi].hp, w.mobs[mi].def.hp);
    }

    #[test]
    fn specialist_skills_need_the_specialist_job_and_their_own_class() {
        let mut w = joined_class(1);
        w.players[0].level = 30;
        let mut s = 0;
        cast_at(&mut w, &mut s, 1007, 0);
        assert_eq!(me(&w).overclock_until, 0, "still on the base job");
        w.players[0].job_tier = 2;
        cast_at(&mut w, &mut s, 2007, 0);
        assert!(me(&w).repair.is_none(), "another class's kit stays shut");
        cast_at(&mut w, &mut s, 1007, 0);
        assert!(me(&w).overclock_until > w.tick, "the Gunner's own kit opens");
    }

    #[test]
    fn jamu_has_its_own_timer_and_does_not_touch_skill_cooldowns() {
        let mut w = joined();
        let mut s = 0;
        w.players[0].hp = 10;
        cast_at(&mut w, &mut s, content::SKILL_JAMU, 0);
        assert!(me(&w).hp > 10);
        assert!(me(&w).jamu_ready > w.tick);
        assert!(me(&w).cooldowns.iter().all(|&c| c == 0));
        let mi = place_mob(&mut w, content::MOB_LAGOON_SKITTER, 5.0, 0.0);
        let id = w.mobs[mi].id;
        cast_at(&mut w, &mut s, 201, id);
        assert!(me(&w).cooldowns[1] > w.tick);
        let ready = me(&w).jamu_ready;
        w.players[0].hp = 10;
        cast_at(&mut w, &mut s, content::SKILL_JAMU, 0);
        assert_eq!(me(&w).hp, 10, "Jamu is still on its own cooldown");
        assert_eq!(me(&w).jamu_ready, ready);
    }

    #[test]
    fn a_lv40_character_sees_thirteen_skills_in_one_packet() {
        let mut w = joined_class(1);
        w.players[0].level = 40;
        w.players[0].job_tier = 3;
        w.send_skills(0);
        let sent = msgs(&mut w);
        let skills = sent
            .into_iter()
            .find_map(|m| match m {
                ServerMsg::Skills { skills } => Some(skills),
                _ => None,
            })
            .expect("skills message");
        assert_eq!(skills.len(), 13, "six base, six specialist, jamu");
        assert!(skills.iter().any(|s| s.id == 1007));
        assert!(skills.iter().any(|s| s.id == 1012));
        assert!(!skills.iter().any(|s| s.id == 2007), "class 2 kit is hidden");
        let msg = ServerMsg::Skills { skills };
        assert!(encode(&msg).len() <= MAX_PACKET);
    }

    fn joined_class(class: u16) -> World {
        let mut w = World::default();
        w.handle(addr(), hello(class));
        w.take_outbox();
        w
    }

    fn place_mob_atl(w: &mut World, kind: u16, dx: f32, dy: f32) -> usize {
        place_mob(w, kind, dx, dy)
    }

    #[test]
    fn idle_players_are_evicted_and_slots_stay_consistent() {
        let mut w = World::default();
        w.handle(addr_n(1), hello(1));
        w.handle(addr_n(2), hello(1));
        w.take_outbox();
        for _ in 0..IDLE_TICKS + 2 {
            w.tick();
            let keep = w.index.get(&addr_n(2)).copied();
            if let Some(i) = keep {
                w.players[i].last_seen = w.tick;
            }
        }
        assert_eq!(w.player_count(), 1);
        assert_eq!(w.index.len(), 1);
        assert_eq!(w.by_id.len(), 1);
        let i = *w.index.get(&addr_n(2)).unwrap();
        assert_eq!(w.by_id[&w.players[i].id], i);
    }

    fn first_snap(w: &mut World) -> Option<ServerMsg> {
        let mut out = None;
        w.for_each_snapshot(|_, m| {
            if out.is_none() {
                out = Some(m.clone());
            }
        });
        out
    }

    #[test]
    fn a_join_gets_a_full_snapshot_and_a_quiet_view_says_nothing() {
        let mut w = joined();
        w.tick();
        w.players[0].last_seen = w.tick;
        let first = first_snap(&mut w);
        assert!(matches!(first, Some(ServerMsg::Snapshot { .. })), "the first message is a keyframe");
        assert!(w.snapshot_delta_for(0).is_none(), "an unchanged view is silence, not an empty packet");
    }

    #[test]
    fn a_crowded_zone_snapshots_less_often() {
        // The threshold is inclusive: 399 players keep 10 Hz, 400 drop to 6.7 Hz.
        assert_eq!(World::snapshot_stride(1), World::SNAPSHOT_TICKS);
        assert_eq!(World::snapshot_stride(World::CROWDED_PLAYERS - 1), World::SNAPSHOT_TICKS);
        assert_eq!(World::snapshot_stride(World::CROWDED_PLAYERS), World::SNAPSHOT_TICKS + 1);
        assert_eq!(World::snapshot_stride(1000), World::SNAPSHOT_TICKS + 1);
    }

    #[test]
    fn a_delta_carries_only_the_entities_that_changed() {
        let mut w = joined();
        w.tick();
        w.players[0].last_seen = w.tick;
        first_snap(&mut w);
        // A second body at the same spawn enters the view once the tick puts it in the grid; nothing else moved.
        w.handle(addr_n(1), hello(1));
        let other = w.players[1].id;
        w.tick();
        let d = w.snapshot_delta_for(0).expect("the newcomer is news");
        match d {
            ServerMsg::SnapshotDelta { players, .. } => {
                assert_eq!(players.len(), 1, "only the new player rides along");
                assert_eq!(players[0].id, other);
            }
            other => panic!("expected a delta, got {other:?}"),
        }
    }

    #[test]
    fn a_delta_names_what_left_the_view() {
        let mut w = joined();
        w.handle(addr_n(1), hello(1));
        let other = w.players[1].id;
        w.tick();
        first_snap(&mut w); // keyframe: the neighbour is now part of the baseline
        w.players[1].x = 90.0;
        w.players[1].y = 90.0;
        w.tick(); // the grid follows the body on the tick
        let d = w.snapshot_delta_for(0).expect("a body left the view");
        match d {
            ServerMsg::SnapshotDelta { players, gone, .. } => {
                assert!(players.iter().all(|p| p.id != other), "the far player is not resent");
                assert!(gone.contains(&other), "the client is told to forget them");
            }
            other => panic!("expected a delta, got {other:?}"),
        }
    }

    /// The id of a living mob that is in the keyframed view, and its index in `w.mobs`.
    fn seen_mob(w: &World) -> (usize, u32) {
        let id = w.players[0]
            .seen_m
            .iter()
            .find(|s| s.kind < 100)
            .map(|s| s.id)
            .expect("the spawn area has a mob in view");
        let i = w.mobs.iter().position(|m| m.id == id).expect("view entry is a mob");
        (i, id)
    }

    #[test]
    fn a_walking_entity_costs_eleven_bytes() {
        let mut w = joined();
        w.tick();
        w.players[0].last_seen = w.tick;
        first_snap(&mut w);
        let (mi, id) = seen_mob(&w);
        w.mobs[mi].x += 0.5;
        let msg = w.snapshot_delta_for(0).expect("the walk is news");
        let len = encode(&msg).len();
        match msg {
            ServerMsg::SnapshotDelta { players, mobs, gone, .. } => {
                assert!(players.is_empty());
                assert_eq!(mobs.len(), 1);
                assert_eq!(mobs[0].id, id);
                assert!(mobs[0].rest.is_none(), "nothing but the position changed");
                assert!(gone.is_empty());
            }
            other => panic!("expected a delta, got {other:?}"),
        }
        // tag(4) + tick(8) + two vector lengths(8+8) + the 13-byte entry + gone length(8)
        assert_eq!(len, 49);
    }

    #[test]
    fn a_change_of_state_carries_the_cheap_half_too() {
        let mut w = joined();
        w.tick();
        w.players[0].last_seen = w.tick;
        first_snap(&mut w);
        let (mi, _) = seen_mob(&w);
        w.mobs[mi].state = if w.mobs[mi].state == 0 { 1 } else { 0 };
        let msg = w.snapshot_delta_for(0).expect("the state change is news");
        let len = encode(&msg).len();
        match msg {
            ServerMsg::SnapshotDelta { mobs, .. } => {
                assert_eq!(mobs.len(), 1);
                let rest = mobs[0].rest.as_ref().expect("state rides in rest");
                assert_eq!(rest.state, w.mobs[mi].state);
            }
            other => panic!("expected a delta, got {other:?}"),
        }
        assert_eq!(len, 49 + 7, "the rest half is seven bytes");
    }

    #[test]
    fn a_keyframe_follows_every_stretch_of_deltas() {
        let mut w = joined();
        let mut keyframes = Vec::new();
        for _ in 0..World::KEYFRAME_TICKS + 2 {
            w.tick();
            for p in &mut w.players {
                p.last_seen = w.tick;
            }
            let now = w.tick;
            w.for_each_snapshot(|_, m| {
                if matches!(m, ServerMsg::Snapshot { .. }) {
                    keyframes.push(now);
                }
            });
        }
        assert_eq!(keyframes.len(), 2, "one keyframe on join, one on schedule: {keyframes:?}");
        assert_eq!(keyframes[1] - keyframes[0], World::KEYFRAME_TICKS);
    }
    // ------------------------------------------------------------------ attunement

    /// A test world with one worn tier-0 weapon (the default test join gives no kit). Level 50 makes every
    /// family usable; the weapon is a knife, so a shield is legal too.
    fn worn_test_weapon(w: &mut World) -> u32 {
        w.players[0].level = 50;
        let fam = gear::FAMILIES.iter().find(|f| f.race == Race::Atlantean && f.tier == 0).unwrap().id;
        let id = gear::weapon_id(fam, gear::WT_KNIFE);
        w.players[0].items.clear();
        w.add_item(0, id, 1);
        assert_eq!(w.players[0].equipment[gear::SLOT_WEAPON as usize], id, "the test weapon is worn");
        id
    }

    fn force_roll(w: &mut World, want: impl Fn(u32) -> bool) {
        for seed in 1..100_000u64 {
            let mut r = seed;
            r ^= r << 13;
            r ^= r >> 7;
            r ^= r << 17;
            if want((r % 100) as u32) {
                w.rng = seed;
                return;
            }
        }
        panic!("no seed produces that roll");
    }

    fn near_pande(w: &mut World) {
        let n = story::npc(story::NPC_WREDA).expect("the Atlantean Pande exists");
        teleport(w, n.x + 1.0, n.y);
    }

    fn ready_to_attune(w: &mut World, grains: u32, kepeng: u64) {
        worn_test_weapon(w);
        near_pande(w);
        w.add_item(0, story::MUSTIKA_GRAIN, grains);
        w.players[0].kepeng = kepeng;
        w.take_outbox();
    }

    fn grain_count(w: &World) -> u32 {
        w.players[0].items.iter().filter(|s| s.id == story::MUSTIKA_GRAIN).map(|s| s.count).sum()
    }

    #[test]
    fn safe_grades_never_fail_and_costs_follow_the_table() {
        let mut w = joined();
        ready_to_attune(&mut w, 20, 5_000);
        let (won_slot, item) = (gear::SLOT_WEAPON, w.players[0].equipment[gear::SLOT_WEAPON as usize]);
        let tier = gear::family_tier(story::item(item).unwrap().family).min(9) as u8;
        let mut grains_left = grain_count(&w);
        let mut kepeng_left = w.players[0].kepeng;
        for next in 1..=4u8 {
            w.tick += ATTUNE_COOLDOWN_TICKS;
            force_roll(&mut w, |r| r >= 99); // even a hopeless roll cannot break +1..+4
            w.attune(0, story::NPC_WREDA, 0, won_slot);
            assert_eq!(w.players[0].equip_grades[won_slot as usize], next, "+{next} was reached");
            grains_left -= attune::grains(next, tier);
            kepeng_left -= attune::fee(next, tier) as u64;
            assert_eq!(grain_count(&w), grains_left, "grains spent for +{next}");
            assert_eq!(w.players[0].kepeng, kepeng_left, "fee paid for +{next}");
            let m = msgs(&mut w);
            assert!(m.iter().any(|m| matches!(m, ServerMsg::AttuneResult { grade, result: 1, .. } if *grade == next)));
            assert!(m.iter().any(|m| matches!(m, ServerMsg::Grades { equip, .. } if equip[won_slot as usize] == next)));
        }
        assert_eq!(w.vein_stir, 6, "six grains burned in total");
        // +5 is the first risky step: with a roll of 60 or worse it snaps and the piece stays +4
        w.tick += ATTUNE_COOLDOWN_TICKS;
        force_roll(&mut w, |r| r >= 60);
        w.attune(0, story::NPC_WREDA, 0, won_slot);
        assert_eq!(w.players[0].equip_grades[won_slot as usize], 4, "the piece keeps +4");
        let m = msgs(&mut w);
        assert!(m.iter().any(|m| matches!(m, ServerMsg::AttuneResult { grade: 4, result: 2, .. })));
    }

    #[test]
    fn a_risky_attempt_needs_grain_and_kepeng_and_spends_nothing_when_refused() {
        let mut w = joined();
        worn_test_weapon(&mut w);
        near_pande(&mut w);
        w.players[0].kepeng = 10_000;
        let before = me(&w).items.len();
        w.attune(0, story::NPC_WREDA, 0, gear::SLOT_WEAPON);
        assert_eq!(me(&w).equip_grades[gear::SLOT_WEAPON as usize], 0, "no grain, no note");
        assert_eq!(me(&w).kepeng, 10_000, "a refused attempt is free");
        assert_eq!(me(&w).items.len(), before, "nothing was taken");
        let m = msgs(&mut w);
        assert!(m.iter().any(|m| matches!(m, ServerMsg::AttuneResult { result: 4, .. })));
        // a grain but no kepeng is refused the same way
        w.add_item(0, story::MUSTIKA_GRAIN, 1);
        w.players[0].kepeng = 0;
        w.tick += ATTUNE_COOLDOWN_TICKS;
        w.attune(0, story::NPC_WREDA, 0, gear::SLOT_WEAPON);
        assert_eq!(me(&w).equip_grades[gear::SLOT_WEAPON as usize], 0);
        assert_eq!(grain_count(&w), 1, "the grain was not touched");
    }

    #[test]
    fn a_failed_seventh_attempt_forgets_one_grade_and_never_destroys_the_piece() {
        let mut w = joined();
        ready_to_attune(&mut w, 20, 5_000);
        let slot = gear::SLOT_WEAPON as usize;
        w.players[0].equip_grades[slot] = 6;
        w.tick += ATTUNE_COOLDOWN_TICKS;
        force_roll(&mut w, |r| r >= 25); // a 25% attempt that snaps
        let item = w.players[0].equipment[slot];
        w.attune(0, story::NPC_WREDA, 0, gear::SLOT_WEAPON);
        assert_eq!(w.players[0].equip_grades[slot], 5, "a failed +7 falls to +5");
        assert_eq!(w.players[0].equipment[slot], item, "the piece survives");
        let m = msgs(&mut w);
        assert!(m.iter().any(|m| matches!(m, ServerMsg::AttuneResult { grade: 5, result: 3, .. })));
        // +7 itself is the cap: nothing more can be taught, and the refusal costs nothing
        w.players[0].equip_grades[slot] = 7;
        w.tick += ATTUNE_COOLDOWN_TICKS;
        let (grains, kepeng) = (grain_count(&w), w.players[0].kepeng);
        w.attune(0, story::NPC_WREDA, 0, gear::SLOT_WEAPON);
        assert_eq!((grain_count(&w), w.players[0].kepeng), (grains, kepeng), "the cap is free");
    }

    #[test]
    fn only_gear_in_reach_can_be_attuned_and_attempts_are_rate_limited() {
        let mut w = joined();
        ready_to_attune(&mut w, 20, 5_000);
        let slot = gear::SLOT_WEAPON;
        // a potion is not a piece
        w.add_item(0, story::POTION_HP_S, 2);
        w.take_outbox();
        let potion = w.players[0].items.iter().position(|s| s.id == story::POTION_HP_S).unwrap() as u8;
        w.attune(0, story::NPC_WREDA, 1, potion);
        assert_eq!(me(&w).items[potion as usize].grade, 0, "a potion cannot be attuned");
        assert_eq!(grain_count(&w), 20, "and it costs nothing");
        // far away: nothing happens
        teleport(&mut w, 60.0, 60.0);
        w.attune(0, story::NPC_WREDA, 0, slot);
        assert_eq!(me(&w).equip_grades[slot as usize], 0, "out of reach");
        // back in reach: the first attempt lands, the immediate repeat is on cooldown
        near_pande(&mut w);
        w.attune(0, story::NPC_WREDA, 0, slot);
        w.attune(0, story::NPC_WREDA, 0, slot);
        assert_eq!(me(&w).equip_grades[slot as usize], 1, "one attempt per two seconds");
        w.tick += ATTUNE_COOLDOWN_TICKS;
        w.attune(0, story::NPC_WREDA, 0, slot);
        assert_eq!(me(&w).equip_grades[slot as usize], 2, "the next attempt after the cooldown works");
    }

    #[test]
    fn removing_a_bag_stack_resends_the_grade_list_in_step_with_the_bag() {
        let mut w = joined();
        ready_to_attune(&mut w, 20, 5_000);
        let slot = gear::SLOT_WEAPON as usize;
        let item = w.players[0].equipment[slot];
        w.attune(0, story::NPC_WREDA, 0, gear::SLOT_WEAPON);
        // Put a potion in front of the weapon's bag copy: using it up shifts every slot after it.
        w.add_item(0, story::POTION_HP_S, 1);
        let pot = w.players[0].items.iter().position(|s| s.id == story::POTION_HP_S).expect("the potion is bagged");
        let stack = w.players[0].items.remove(pot);
        w.players[0].items.insert(0, stack);
        w.players[0].hp = 1;
        w.take_outbox();
        w.use_item(0, 0);
        let m = msgs(&mut w);
        let bags = m
            .iter()
            .find_map(|m| if let ServerMsg::Grades { bag, .. } = m { Some(bag.clone()) } else { None })
            .expect("a bag removal resends the grade list");
        let at = w.players[0].items.iter().position(|s| s.id == item).expect("the weapon is still bagged");
        assert_eq!(bags[at], 1, "the grades line up with the shifted bag");
    }

    #[test]
    fn a_burned_grain_stack_does_not_shift_the_attunement_target() {
        let mut w = joined();
        ready_to_attune(&mut w, 1, 500); // one grain: the stack empties when it is spent
        let fam = gear::FAMILIES.iter().find(|f| f.race == Race::Atlantean && f.tier == 0).unwrap().id;
        let spare = gear::weapon_id(fam, gear::WT_SWORD); // the knife slot is taken, so this one stays bagged
        w.add_item(0, spare, 1);
        // Put the grain stack in front of the spare: emptying it used to shift the spare down one slot.
        let gi = w.players[0].items.iter().position(|s| s.id == story::MUSTIKA_GRAIN).unwrap();
        let g = w.players[0].items.remove(gi);
        w.players[0].items.insert(0, g);
        let bag = w.players[0].items.iter().position(|s| s.id == spare).unwrap() as u8;
        w.take_outbox();
        w.attune(0, story::NPC_WREDA, 1, bag);
        let after = me(&w).items.iter().position(|s| s.id == spare).expect("the spare is still bagged");
        assert_eq!(me(&w).items[after].grade, 1, "the piece at the chosen index took the note");
        assert_eq!(grain_count(&w), 0, "the grain was burned");
        assert_eq!(me(&w).equip_grades[gear::SLOT_WEAPON as usize], 0, "nothing worn was graded by mistake");
        assert_eq!(me(&w).items.iter().filter(|s| s.id == spare).count(), 1, "the spare was not lost");
    }

    #[test]
    fn an_attuned_worn_piece_keeps_its_grade_when_taken_off() {
        let mut w = joined();
        ready_to_attune(&mut w, 20, 5_000);
        let slot = gear::SLOT_WEAPON as usize;
        let item = w.players[0].equipment[slot];
        w.attune(0, story::NPC_WREDA, 0, gear::SLOT_WEAPON);
        assert_eq!(me(&w).equip_grades[slot], 1, "the worn piece holds +1");
        w.unequip(0, gear::SLOT_WEAPON);
        let bag = me(&w).items.iter().position(|s| s.id == item).expect("the weapon stays in the bag");
        assert_eq!(me(&w).items[bag].grade, 1, "the note went back into the bag copy");
        w.equip(0, item, false);
        assert_eq!(me(&w).equip_grades[slot], 1, "wearing it again brings the note back");
    }

    #[test]
    fn worn_and_bagged_pieces_both_attune_and_the_grade_stays_with_the_instance() {
        let mut w = joined();
        ready_to_attune(&mut w, 20, 5_000);
        let fam = gear::FAMILIES.iter().find(|f| f.race == Race::Atlantean && f.tier == 0).unwrap().id;
        let upper = gear::item_id(fam, gear::SLOT_UPPER as usize);
        w.add_item(0, upper, 1); // the upper slot is empty, so this one is worn
        assert_eq!(me(&w).equipment[gear::SLOT_UPPER as usize], upper);
        let spare = upper;
        w.add_item(0, spare, 1); // gear never stacks: the second copy stays in the bag
        let bag = me(&w).items.iter().position(|s| s.id == spare).expect("the spare is bagged") as u8;
        w.tick += ATTUNE_COOLDOWN_TICKS;
        w.attune(0, story::NPC_WREDA, 1, bag);
        assert_eq!(me(&w).items[bag as usize].grade, 1, "the bagged piece learned a note");
        assert_eq!(me(&w).equip_grades[gear::SLOT_UPPER as usize], 0, "the worn piece is untouched");
        // taking the worn copy off and wearing the bagged copy brings its grade with it
        w.unequip(0, gear::SLOT_UPPER);
        w.equip(0, spare, false);
        assert_eq!(me(&w).equipment[gear::SLOT_UPPER as usize], spare);
        assert_eq!(me(&w).equip_grades[gear::SLOT_UPPER as usize], 1);
    }

    /// Two bag copies of one definition, with their own grades, and nothing worn (test setup only).
    fn two_copies(w: &mut World, id: u32, g1: u8, g2: u8) -> (u32, u32) {
        let p = &mut w.players[0];
        p.items.clear();
        p.equipment = [0; EQUIP_SLOTS];
        p.equip_uid = [0; EQUIP_SLOTS];
        p.equip_grades = [0; EQUIP_SLOTS];
        (p.push_item(id, 1, g1), p.push_item(id, 1, g2))
    }

    fn grade_of(w: &World, uid: u32) -> u8 {
        me(w).items.iter().find(|s| s.uid == uid).map_or(255, |s| s.grade)
    }

    #[test]
    fn equipping_a_duplicate_moves_only_that_uid() {
        let mut w = joined();
        w.players[0].level = 50;
        let fam = gear::FAMILIES.iter().find(|f| f.race == Race::Atlantean && f.tier == 0).unwrap().id;
        let upper = gear::item_id(fam, gear::SLOT_UPPER as usize);
        let (plain, attuned) = two_copies(&mut w, upper, 0, 4);
        let slot = gear::SLOT_UPPER as usize;
        w.equip_uid(0, attuned, false);
        assert_eq!(me(&w).equipment[slot], upper, "the definition keeps every stat path unchanged");
        assert_eq!(me(&w).equip_uid[slot], attuned, "the slot names the attuned copy");
        assert_eq!(me(&w).equip_grades[slot], 4, "its grade came with it");
        assert_eq!(grade_of(&w, plain), 0, "the twin never left the bag and kept +0");
        assert_eq!(me(&w).items.len(), 2, "worn gear still sits in the bag");
        // the grade goes back onto the worn uid, never onto the first copy of the definition
        w.unequip(0, gear::SLOT_UPPER);
        assert_eq!(grade_of(&w, attuned), 4);
        assert_eq!(grade_of(&w, plain), 0);
        assert_eq!(me(&w).equip_uid[slot], 0);
    }

    #[test]
    fn attuning_a_worn_duplicate_raises_only_its_uid() {
        let mut w = joined();
        ready_to_attune(&mut w, 20, 5_000);
        let fam = gear::FAMILIES.iter().find(|f| f.race == Race::Atlantean && f.tier == 0).unwrap().id;
        let upper = gear::item_id(fam, gear::SLOT_UPPER as usize);
        let (plain, worn) = {
            let p = &mut w.players[0];
            (p.push_item(upper, 1, 0), p.push_item(upper, 1, 0))
        };
        w.equip_uid(0, worn, false);
        w.tick += ATTUNE_COOLDOWN_TICKS;
        w.attune_uid(0, story::NPC_WREDA, worn);
        let slot = gear::SLOT_UPPER as usize;
        assert_eq!(me(&w).equip_uid[slot], worn, "still the same instance");
        assert_eq!(me(&w).equip_grades[slot], 1, "the first note holds");
        assert_eq!(grade_of(&w, worn), 1, "the worn copy's bag entry is in step");
        assert_eq!(grade_of(&w, plain), 0, "the bag twin learned nothing");
    }

    #[test]
    fn selling_one_duplicate_leaves_the_other_untouched_and_a_replay_sells_nothing() {
        let mut w = joined();
        let t = story::NPC_SARIMAH;
        near_trader(&mut w, t);
        let fam = gear::FAMILIES.iter().find(|f| f.race == Race::Atlantean && f.tier == 0).unwrap().id;
        let upper = gear::item_id(fam, gear::SLOT_UPPER as usize);
        let (first, second) = two_copies(&mut w, upper, 0, 3);
        let purse = me(&w).kepeng;
        w.sell_uid(0, t, first, 1);
        assert!(me(&w).uid_index(first).is_none(), "the named instance is gone");
        assert!(me(&w).uid_index(second).is_some() && grade_of(&w, second) == 3, "its twin survives with its grade");
        let paid = me(&w).kepeng;
        assert_eq!(paid, purse + story::sell_price(story::item(upper).unwrap()) as u64);
        // Replaying the same request finds no such uid: nothing is minted twice.
        w.sell_uid(0, t, first, 1);
        assert_eq!(me(&w).kepeng, paid, "a replayed uid sells nothing");
        // A worn duplicate is refused by identity, and its bag twin is still sellable.
        w.equip_uid(0, second, false);
        w.sell_uid(0, t, second, 1);
        assert!(me(&w).uid_index(second).is_some(), "take the worn piece off first");
        assert_eq!(me(&w).kepeng, paid);
    }

    #[test]
    fn duplicate_grades_survive_save_and_restore_on_the_same_uids() {
        let mut w = joined();
        w.players[0].level = 50;
        let fam = gear::FAMILIES.iter().find(|f| f.race == Race::Atlantean && f.tier == 0).unwrap().id;
        let upper = gear::item_id(fam, gear::SLOT_UPPER as usize);
        let (plain, attuned) = two_copies(&mut w, upper, 0, 5);
        w.equip_uid(0, attuned, false);
        let saved = w.to_save(0);
        let mut w2 = joined();
        w2.apply_save(0, &saved);
        let slot = gear::SLOT_UPPER as usize;
        assert_eq!(me(&w2).equipment[slot], upper);
        assert_eq!(me(&w2).equip_uid[slot], attuned, "the slot still names the attuned copy");
        assert_eq!(me(&w2).equip_grades[slot], 5);
        assert_eq!(grade_of(&w2, plain), 0, "the plain twin stayed plain");
        assert_eq!(grade_of(&w2, attuned), 5);
        let fresh = { let p = &mut w2.players[0]; p.push_item(upper, 1, 0) };
        assert!(fresh != plain && fresh != attuned, "new entries can never reuse a restored uid");
    }

    #[test]
    fn an_attuned_piece_counts_for_more_and_observers_hear_its_sheen() {
        let mut w = joined();
        w.handle(addr_n(1), hello(1)); // a second Atlantean in the same zone
        ready_to_attune(&mut w, 20, 5_000);
        let slot = gear::SLOT_WEAPON as usize;
        let base = story::item(w.players[0].equipment[slot]).unwrap();
        let dmg_before = w.players[0].weapon_damage();
        w.players[0].equip_grades[slot] = 4;
        let expected = attune::scaled(base.bonus_damage, 4)
            + content::BASE_WEAPON_DAMAGE
            + content::DAMAGE_PER_LEVEL * (w.players[0].level - 1);
        assert_eq!(w.players[0].weapon_damage(), expected, "a +4 piece adds 16% of its own damage");
        assert!(w.players[0].weapon_damage() > dmg_before, "the grade is power, not decoration");
        // an observer learns the grades beside the keyframe
        w.tick(); // rebuild the interest grid so the second player is in view
        w.take_outbox();
        let snap = w.snapshot_for(1);
        assert!(matches!(snap, ServerMsg::Snapshot { .. }));
        let m = msgs(&mut w);
        assert!(m.iter().any(|m| matches!(m, ServerMsg::PlayerGrades { grades, .. } if grades[5] == 4)));
    }

    #[test]
    fn moving_breaks_a_vein_channel_without_yielding_grain() {
        let mut w = joined();
        teleport(&mut w, 60.0, 42.0);
        w.use_node(0, story::NODE_WEEPING_CORE);
        assert!(me(&w).channel.as_ref().is_some_and(|c| c.mine));
        w.players[0].dir = (1.0, 0.0);
        tick_n(&mut w, 3);
        assert!(me(&w).channel.is_none(), "a step breaks the hold");
        tick_n(&mut w, MINE_SECS as u64 * TICK_HZ);
        assert!(!me(&w).items.iter().any(|s| s.id == story::MUSTIKA_GRAIN), "an interrupted channel yields nothing");
    }

    #[test]
    fn the_daily_mining_tally_survives_the_save() {
        let mut w = joined();
        teleport(&mut w, 60.0, 42.0);
        w.use_node(0, story::NODE_WEEPING_CORE);
        tick_n(&mut w, MINE_SECS as u64 * TICK_HZ + 2);
        let saved = w.to_save(0);
        assert_eq!(saved.grain_day, (day_number(), 1));
        let mut w2 = joined();
        w2.apply_save(0, &saved);
        let token = w2.players[0].token;
        assert_eq!(w2.grain_day.get(&token), Some(&(day_number(), 1)), "a relog cannot mine past the cap");
    }

    #[test]
    fn grades_round_trip_through_the_save() {
        let mut w = joined();
        let worn = gear::SLOT_WEAPON as usize;
        worn_test_weapon(&mut w);
        w.players[0].equip_grades[worn] = 5;
        w.add_item(0, story::MUSTIKA_GRAIN, 1);
        let bag = w.players[0].items.iter().position(|s| s.id == story::MUSTIKA_GRAIN).unwrap();
        w.players[0].items[bag].grade = 3;
        let saved = w.to_save(0);
        assert_eq!(saved.items.iter().find(|(id, ..)| *id == story::MUSTIKA_GRAIN).unwrap().2, 3);
        assert_eq!(saved.equipment[worn].2, 5, "(definition, worn uid, grade)");
        let mut w2 = joined();
        w2.apply_save(0, &saved);
        assert_eq!(w2.players[0].equip_grades[worn], 5);
        assert_eq!(w2.players[0].items.iter().find(|s| s.id == story::MUSTIKA_GRAIN).unwrap().grade, 3);
    }

    // ---------------------------------------------------------------- Penjaga spirit slot

    fn spirit_ready(w: &mut World) {
        w.add_item(0, story::ITEM_DWADASA_MUSTIKA, 1);
        w.add_item(0, story::MUSTIKA_GRAIN, 2);
        teleport(w, 60.0, 42.0);
        w.players[0].last_hurt = 0;
        w.take_outbox();
    }

    fn stone_count(w: &World, vessel: u32) -> u32 {
        w.players[0].items.iter().filter(|s| s.id == vessel).map(|s| s.count).sum()
    }

    #[test]
    fn bind_needs_the_matching_site_and_two_grains() {
        let mut w = joined();
        spirit_ready(&mut w);
        w.spirit_action(0, story::NODE_COLD_HEARTH, 0);
        assert!(me(&w).spirit.is_none(), "a wrong site binds nothing");
        assert_eq!(grain_count(&w), 2, "a refusal spends nothing");

        w.spirit_action(0, story::NODE_WEEPING_CORE, 0);
        let s = me(&w).spirit.expect("the stone bound at its site");
        assert_eq!(s.vessel, story::ITEM_DWADASA_MUSTIKA);
        assert!(s.bound);
        assert_eq!(s.bond, 1);
        assert_eq!(grain_count(&w), 0, "binding burns two grains");
        assert_eq!(stone_count(&w, story::ITEM_DWADASA_MUSTIKA), 1, "the stone stays in the bag");
        assert_eq!(w.vein_stir, 1, "a binding stirs the Vein");
    }

    #[test]
    fn bind_refuses_a_second_spirit_and_a_wrong_people() {
        let mut w = joined();
        spirit_ready(&mut w);
        w.spirit_action(0, story::NODE_WEEPING_CORE, 0);
        w.add_item(0, story::MUSTIKA_GRAIN, 2);
        w.take_outbox();
        w.spirit_action(0, story::NODE_WEEPING_CORE, 0);
        assert_eq!(me(&w).spirit.unwrap().bound, true);
        assert_eq!(grain_count(&w), 2, "binding twice is refused before any spend");

        let mut g = World::new(&zone::ASH_PEAK);
        g.handle(addr(), hello(4));
        g.add_item(0, story::ITEM_DWADASA_MUSTIKA, 1);
        g.add_item(0, story::MUSTIKA_GRAIN, 2);
        g.take_outbox();
        g.spirit_action(0, story::NODE_COLD_HEARTH, 0);
        assert!(g.players[0].spirit.is_none(), "another people's stone is not a vessel");
        assert_eq!(grain_count(&g), 2);
    }

    #[test]
    fn release_keeps_the_stone_and_ikatan_and_rebind_costs_one_grain() {
        let mut w = joined();
        spirit_ready(&mut w);
        w.spirit_action(0, story::NODE_WEEPING_CORE, 0);
        w.players[0].spirit = me(&w).spirit.map(|s| SpiritSlot { bond: 42, ..s });
        w.spirit_action(0, story::NODE_WEEPING_CORE, 1);
        let s = me(&w).spirit.unwrap();
        assert!(!s.bound);
        assert_eq!(s.bond, 42, "the sleeping stone keeps the bond");
        assert_eq!(stone_count(&w, story::ITEM_DWADASA_MUSTIKA), 1);
        assert_eq!(w.vein_stir, 2, "releasing also stirs the Vein");

        w.add_item(0, story::MUSTIKA_GRAIN, 1);
        w.take_outbox();
        w.spirit_action(0, story::NODE_WEEPING_CORE, 0);
        let s = me(&w).spirit.unwrap();
        assert!(s.bound);
        assert_eq!(s.bond, 42, "waking the same stone does not reset ikatan");
        assert_eq!(grain_count(&w), 0, "a rebind costs one grain");
        assert_eq!(stone_count(&w, story::ITEM_DWADASA_MUSTIKA), 1, "never a second copy");
    }

    #[test]
    fn kill_bond_hits_the_daily_cap_and_survives_the_save() {
        let mut w = joined();
        spirit_ready(&mut w);
        w.spirit_action(0, story::NODE_WEEPING_CORE, 0);
        for _ in 0..15 {
            w.spirit_on_kill(0, 10);
        }
        let s = me(&w).spirit.unwrap();
        assert_eq!(s.bond, 21, "1 + 20 bond, then the daily cap stops it");
        assert_eq!(me(&w).spirit_day.1, spirit::DAY_CAP);
        w.spirit_on_kill(0, 10);
        assert_eq!(me(&w).spirit.unwrap().bond, 21, "no bond past the cap");
        w.spirit_on_kill(0, 1);
        assert_eq!(me(&w).spirit.unwrap().bond, 21, "trivial kills never bond");

        let saved = w.to_save(0);
        assert_eq!(saved.spirit.map(|s| s.bond), Some(21));
        let mut w2 = joined();
        w2.apply_save(0, &saved);
        assert_eq!(me(&w2).spirit.map(|s| s.bond), Some(21), "ikatan survives a relog");
        assert_eq!(me(&w2).spirit_day.1, spirit::DAY_CAP, "the cap survives too");
        assert_eq!(stone_count(&w2, story::ITEM_DWADASA_MUSTIKA), 1);
    }

    #[test]
    fn weekly_rite_gives_fifteen_once_and_clears_gelisah() {
        let mut w = joined();
        spirit_ready(&mut w);
        w.spirit_action(0, story::NODE_WEEPING_CORE, 0);
        w.add_item(0, story::MUSTIKA_GRAIN, 2);
        w.players[0].spirit = me(&w).spirit.map(|s| SpiritSlot { bond: 50, strain: 3, ..s });
        w.players[0].spirit_week = day_number() / 7 - 1;
        w.take_outbox();
        w.spirit_action(0, story::NODE_WEEPING_CORE, 2);
        let s = me(&w).spirit.unwrap();
        assert_eq!(s.bond, 65);
        assert_eq!(s.strain, 0, "the rite quiets the spirit");
        assert_eq!(grain_count(&w), 1);
        w.spirit_action(0, story::NODE_WEEPING_CORE, 2);
        assert_eq!(me(&w).spirit.unwrap().bond, 65, "only one rite per week");
        assert_eq!(grain_count(&w), 1);
    }

    #[test]
    fn death_costs_bond_and_quiet_but_never_the_stone() {
        let mut w = joined();
        spirit_ready(&mut w);
        w.spirit_action(0, story::NODE_WEEPING_CORE, 0);
        w.players[0].spirit = me(&w).spirit.map(|s| SpiritSlot { bond: 10, ..s });
        w.spirit_on_death(0);
        let s = me(&w).spirit.unwrap();
        assert_eq!(s.bond, 5);
        assert_eq!(s.strain, 1);
        assert!(s.bound);
        assert_eq!(stone_count(&w, story::ITEM_DWADASA_MUSTIKA), 1);
    }

    #[test]
    fn atlantean_ward_intercedes_once_per_cooldown_below_thirty_percent() {
        let mut w = joined();
        spirit_ready(&mut w);
        w.spirit_action(0, story::NODE_WEEPING_CORE, 0);
        w.players[0].spirit = me(&w).spirit.map(|s| SpiritSlot { bond: 50, ..s });
        let max = me(&w).max_hp();
        w.players[0].hp = max * 40 / 100;
        let taken = w.spirit_ward(0, max);
        assert!(taken < max, "rank 3 intercedes for more than a quarter");
        assert_eq!(taken, max * 65 / 100);
        assert!(me(&w).spirit.unwrap().ready > w.tick);
        assert_eq!(w.spirit_ward(0, max), max, "the ward needs its cooldown back");

        w.players[0].hp = max * 40 / 100;
        w.players[0].spirit = me(&w).spirit.map(|s| SpiritSlot { strain: 5, ready: 0, ..s });
        assert_eq!(w.spirit_ward(0, max), max, "a dormant spirit does not answer");
    }

    #[test]
    fn garudhar_brand_answers_every_third_direct_hit_and_ignores_burn_ticks() {
        let mut w = World::new(&zone::ASH_PEAK);
        w.handle(addr(), hello(4));
        w.take_outbox();
        w.players[0].spirit = Some(SpiritSlot {
            vessel: story::ITEM_BARA_MUSTIKA,
            bond: 100,
            strain: 0,
            bound: true,
            counter: 0,
            ready: 0,
            rest_at: 0,
        });
        let mi = mob_idx(&w, w.mobs[0].kind);
        w.mobs[mi].hp = 10_000;
        w.mobs[mi].burn = None;
        w.hit_mob_direct(0, mi, 100);
        w.hit_mob_direct(0, mi, 100);
        assert!(w.mobs[mi].burn.is_none(), "rank 5 brands on the third hit");
        w.hit_mob_direct(0, mi, 100);
        assert_eq!(w.mobs[mi].burn.map(|b| b.dmg), Some(15), "15% of the blow per second");

        w.mobs[mi].burn = None;
        w.players[0].spirit = me(&w).spirit.map(|s| SpiritSlot { counter: 0, ..s });
        let owner = me(&w).id;
        for _ in 0..3 {
            w.hit_mob_owner(owner, mi, 100);
        }
        assert!(w.mobs[mi].burn.is_none(), "burn ticks, turrets and zones never advance the counter");

        w.players[0].spirit = me(&w).spirit.map(|s| SpiritSlot { strain: 5, counter: 0, ..s });
        for _ in 0..3 {
            w.hit_mob_direct(0, mi, 100);
        }
        assert!(w.mobs[mi].burn.is_none(), "a dormant spirit does not brand");
    }

    #[test]
    fn gelisah_five_parks_the_spirit_and_rest_clears_one_per_minute() {
        let mut w = joined();
        spirit_ready(&mut w);
        w.spirit_action(0, story::NODE_WEEPING_CORE, 0);
        w.players[0].spirit = me(&w).spirit.map(|s| SpiritSlot { strain: 2, rest_at: w.tick + spirit::REST_TICKS, ..s });
        w.spirit_rest(0);
        assert_eq!(me(&w).spirit.unwrap().strain, 2, "not before the minute is up");
        w.tick += spirit::REST_TICKS;
        w.spirit_rest(0);
        assert_eq!(me(&w).spirit.unwrap().strain, 1);
    }

    fn auras(w: &mut World) -> Vec<(SocketAddr, u32, u32, u8)> {
        w.take_outbox()
            .into_iter()
            .filter_map(|(a, m)| match m {
                ServerMsg::SpiritAura { id, vessel, rank } => Some((a, id, vessel, rank)),
                _ => None,
            })
            .collect()
    }

    #[test]
    fn binding_announces_the_companion_and_release_clears_it() {
        let mut w = joined();
        spirit_ready(&mut w);
        w.handle(addr_n(1), hello(1));
        w.players[1].x = 61.0;
        w.players[1].y = 42.0;
        tick_n(&mut w, 1);
        w.take_outbox();
        w.spirit_action(0, story::NODE_WEEPING_CORE, 0);
        let id = me(&w).id;
        let seen = auras(&mut w);
        assert!(
            seen.iter().any(|&(a, aid, vessel, rank)| a == addr()
                && aid == id
                && vessel == story::ITEM_DWADASA_MUSTIKA
                && rank == 1),
            "the binder sees their own companion wake"
        );
        assert!(
            seen.iter().any(|&(a, aid, ..)| a == addr_n(1) && aid == id),
            "a player in reach learns the companion appeared"
        );

        w.spirit_action(0, story::NODE_WEEPING_CORE, 1);
        let seen = auras(&mut w);
        assert!(
            seen.iter().any(|&(a, aid, vessel, rank)| a == addr_n(1) && aid == id && vessel == 0 && rank == 0),
            "release tells the neighbour the companion is gone"
        );
    }

    #[test]
    fn a_keyframe_repairs_a_companion_seen_for_the_first_time() {
        let mut w = joined();
        spirit_ready(&mut w);
        w.spirit_action(0, story::NODE_WEEPING_CORE, 0);
        w.handle(addr_n(1), hello(1));
        w.players[1].x = 61.0;
        w.players[1].y = 42.0;
        tick_n(&mut w, 1);
        w.take_outbox();
        let id = me(&w).id;
        let _ = w.snapshot_for(1);
        let seen = auras(&mut w);
        assert!(
            seen.iter().any(|&(a, aid, vessel, rank)| a == addr_n(1)
                && aid == id
                && vessel == story::ITEM_DWADASA_MUSTIKA
                && rank == 1),
            "walking into view repairs a companion the client never saw"
        );

        w.spirit_action(0, story::NODE_WEEPING_CORE, 1);
        w.take_outbox();
        let _ = w.snapshot_for(1);
        assert!(auras(&mut w).is_empty(), "a sleeping spirit costs the keyframe nothing");
    }

    #[test]
    fn a_rank_change_reannounces_the_companion() {
        let mut w = joined();
        spirit_ready(&mut w);
        w.spirit_action(0, story::NODE_WEEPING_CORE, 0);
        w.players[0].spirit_day = (day_number(), 0);
        w.players[0].spirit = me(&w).spirit.map(|s| SpiritSlot { bond: 48, ..s });
        w.take_outbox();
        w.spirit_on_kill(0, 10);
        assert_eq!(me(&w).spirit.unwrap().bond, 50, "the kill crosses rank 3");
        let seen = auras(&mut w);
        assert!(
            seen.iter().any(|&(a, _, _, rank)| a == addr() && rank == 3),
            "the invisible rank number is resent when it changes"
        );
    }

    // ------------------------------------------------------------------ player trading

    fn two_players() -> World {
        let mut w = World::default();
        w.handle(addr_n(0), ClientMsg::Hello { name: "a".into(), class: 1, token: 0, app: [0; 7] });
        w.handle(addr_n(1), ClientMsg::Hello { name: "b".into(), class: 1, token: 0, app: [0; 7] });
        w.take_outbox();
        w
    }

    fn tell(w: &mut World, n: u16, seq: &mut u32, f: impl FnOnce(u32) -> ClientMsg) {
        *seq += 1;
        w.handle(addr_n(n), f(*seq));
    }

    /// Two players standing together with nothing in the bag, and an open trade between them.
    fn open_trade(w: &mut World) -> (u32, u32, u32) {
        let (ida, idb) = (w.players[0].id, w.players[1].id);
        for p in &mut w.players {
            p.items.clear();
            p.equipment = [0; EQUIP_SLOTS];
            p.equip_uid = [0; EQUIP_SLOTS];
            p.equip_grades = [0; EQUIP_SLOTS];
        }
        let mut sa = 0u32;
        let mut sb = 0u32;
        tell(w, 0, &mut sa, |q| ClientMsg::TradeInvite { seq: q, target: idb });
        tell(w, 1, &mut sb, |q| ClientMsg::TradeAccept { seq: q, from: ida });
        w.take_outbox();
        let upper = gear::FAMILIES
            .iter()
            .find(|f| f.race == Race::Atlantean && f.tier == 0)
            .map(|f| gear::item_id(f.id, gear::SLOT_UPPER as usize))
            .unwrap();
        (ida, idb, upper)
    }

    #[test]
    fn a_trade_swaps_the_named_duplicates_and_journals_both_halves() {
        let mut w = two_players();
        let (ida, idb, upper) = open_trade(&mut w);
        let a_plain = w.players[0].push_item(upper, 1, 0);
        let a_rich = w.players[0].push_item(upper, 1, 4);
        let b_piece = w.players[1].push_item(upper, 1, 2);
        w.players[0].kepeng = 50;
        w.players[1].kepeng = 5;
        let mut sa = 2u32;
        let mut sb = 2u32;
        tell(&mut w, 0, &mut sa, |q| ClientMsg::TradeOffer { seq: q, uid: a_rich });
        tell(&mut w, 1, &mut sb, |q| ClientMsg::TradeOffer { seq: q, uid: b_piece });
        tell(&mut w, 0, &mut sa, |q| ClientMsg::TradeKepeng { seq: q, amount: 40 });
        tell(&mut w, 1, &mut sb, |q| ClientMsg::TradeKepeng { seq: q, amount: 5 });
        tell(&mut w, 0, &mut sa, |q| ClientMsg::TradeLock { seq: q, on: true });
        tell(&mut w, 1, &mut sb, |q| ClientMsg::TradeLock { seq: q, on: true });

        assert!(w.trades.is_empty(), "a done trade leaves no window open");
        let a_grades: Vec<u8> = w.players[0].items.iter().filter(|s| s.id == upper).map(|s| s.grade).collect();
        assert_eq!(a_grades, vec![0, 2], "A keeps the plain twin and gains B's +2");
        assert!(w.players[0].items.iter().any(|s| s.uid == a_plain), "the plain twin never moved");
        assert_eq!(w.players[0].kepeng, 15, "A paid 40 and was paid 5");
        assert_eq!(w.players[1].kepeng, 40, "B paid 5 and was paid 40");
        let b_item = w.players[1].items.iter().find(|s| s.id == upper).expect("B has the traded piece");
        assert_eq!(b_item.grade, 4, "the grade travels with the instance, not the definition");
        assert_ne!(b_item.uid, b_piece, "the receiver allocates from its own counter, never inherits the giver's");
        assert!(!w.players[0].items.iter().any(|s| s.uid == a_rich), "the traded piece left A's bag");

        let journal = w.ledger.journal();
        let pass = journal
            .iter()
            .find_map(|e| match e {
                ledger::Entry::Pass { item, from, from_uid, to, to_uid, .. }
                    if *item == upper && *from == ida && *from_uid == a_rich =>
                {
                    Some((*to, *to_uid))
                }
                _ => None,
            })
            .expect("the trade journals the piece it moved");
        assert_eq!(pass.0, idb);
        assert_eq!(pass.1, b_item.uid, "the journal names the receiver's fresh uid");
        assert!(journal.iter().any(|e| matches!(e, ledger::Entry::Credit { to, amount: 40, .. } if *to == idb)));
        assert!(journal.iter().any(|e| matches!(e, ledger::Entry::Debit { from, amount: 40, .. } if *from == ida)));
    }

    #[test]
    fn a_change_after_a_lock_clears_it_and_commits_nothing() {
        let mut w = two_players();
        let (_ida, _idb, upper) = open_trade(&mut w);
        let a_item = w.players[0].push_item(upper, 1, 1);
        let b_item = w.players[1].push_item(upper, 1, 2);
        let mut sa = 2u32;
        let mut sb = 2u32;
        tell(&mut w, 0, &mut sa, |q| ClientMsg::TradeOffer { seq: q, uid: a_item });
        tell(&mut w, 0, &mut sa, |q| ClientMsg::TradeLock { seq: q, on: true });
        assert!(w.trades[0].a_ok);
        // B adds a piece after A locked: A's lock must fall, so nothing can commit behind A's back.
        tell(&mut w, 1, &mut sb, |q| ClientMsg::TradeOffer { seq: q, uid: b_item });
        assert!(!w.trades[0].a_ok && !w.trades[0].b_ok, "any change unlocks both sides");
        tell(&mut w, 1, &mut sb, |q| ClientMsg::TradeLock { seq: q, on: true });
        assert_eq!(w.players[0].items.len(), 1, "one lock and one offer is not a trade");
        tell(&mut w, 0, &mut sa, |q| ClientMsg::TradeLock { seq: q, on: true });
        assert!(w.trades.is_empty(), "both locks commit");
        assert_eq!(w.players[0].items[0].grade, 2, "the pieces swapped");
        assert_eq!(w.players[1].items[0].grade, 1);
    }

    #[test]
    fn walking_away_or_dying_closes_the_window_and_moves_nothing() {
        let mut w = two_players();
        let (_ida, _idb, upper) = open_trade(&mut w);
        let a_item = w.players[0].push_item(upper, 1, 3);
        let mut sa = 2u32;
        tell(&mut w, 0, &mut sa, |q| ClientMsg::TradeOffer { seq: q, uid: a_item });
        w.players[1].x += TRADE_LEAVE_RANGE + 2.0;
        w.tick();
        assert!(w.trades.is_empty(), "an out-of-range trade closes on the tick");
        assert!(w.players[0].items.iter().any(|s| s.uid == a_item), "the offered piece never left the bag");
        let closed = msgs(&mut w).iter().any(|m| matches!(m, ServerMsg::TradeClosed { result: 0, .. }));
        assert!(closed, "both ends are told it ended");

        // A second trade dies with its partner.
        let mut w = two_players();
        let (_ida, _idb, _upper) = open_trade(&mut w);
        w.players[1].dead_until = Some(w.tick + 100);
        w.tick();
        assert!(w.trades.is_empty(), "a dead body cannot keep a trade open");
    }

    #[test]
    fn worn_and_quest_pieces_cannot_be_offered() {
        let mut w = two_players();
        let (_ida, _idb, upper) = open_trade(&mut w);
        let worn = w.players[0].push_item(upper, 1, 0);
        w.players[0].equipment[gear::SLOT_UPPER as usize] = upper;
        w.players[0].equip_uid[gear::SLOT_UPPER as usize] = worn;
        let quest = w.players[0].push_item(story::ITEM_CONDUIT_SHARD, 1, 0);
        let mut sa = 2u32;
        tell(&mut w, 0, &mut sa, |q| ClientMsg::TradeOffer { seq: q, uid: worn });
        tell(&mut w, 0, &mut sa, |q| ClientMsg::TradeOffer { seq: q, uid: quest });
        assert!(w.trades[0].a_items.is_empty(), "neither a worn piece nor a quest piece is offerable");
        let notices = msgs(&mut w);
        assert!(notices.iter().any(|m| matches!(m, ServerMsg::Notice { kind: 4, text } if text.contains("Take that piece off"))));
        assert!(notices.iter().any(|m| matches!(m, ServerMsg::Notice { kind: 4, text } if text.contains("quest piece"))));
    }

    /// Invite player 0 asks player 1; player 1 accepts. Returns the two ids.
    fn form_party(w: &mut World) -> (u32, u32) {
        let (ida, idb) = (w.players[0].id, w.players[1].id);
        let mut sa = 0u32;
        let mut sb = 0u32;
        tell(w, 0, &mut sa, |q| ClientMsg::PartyInvite { seq: q, target: idb });
        tell(w, 1, &mut sb, |q| ClientMsg::PartyAccept { seq: q, from: ida });
        w.take_outbox();
        (ida, idb)
    }

    #[test]
    fn a_party_forms_and_shares_the_kill() {
        let mut w = two_players();
        let (ida, idb) = form_party(&mut w);
        assert_eq!(w.parties.len(), 1);
        assert_eq!(w.parties[0].leader, ida);
        assert_eq!(w.parties[0].members, vec![ida, idb]);
        assert_eq!(w.players[1].party, 1);

        // Kill credit carries to a member within range: same XP, but the drop is still the killer's.
        let mi = w.mobs.iter().position(|m| !m.add && !m.def.boss && m.def.xp > 0).unwrap();
        let (before, bag) = (w.players[1].xp, w.players[1].items.len());
        w.credit_kill(0, mi);
        assert!(w.players[1].xp > before, "a nearby member shares the kill's xp");
        assert_eq!(w.players[1].items.len(), bag, "loot stays with the killer");

        // Standing across the zone does not earn another's kills.
        w.players[1].x = (w.players[0].x + PARTY_SHARE_RANGE + 5.0).clamp(-MAP_HALF, MAP_HALF);
        let mi = w.mobs.iter().position(|m| !m.add && !m.def.boss && m.def.xp > 0).unwrap();
        let before = w.players[1].xp;
        w.credit_kill(0, mi);
        assert_eq!(w.players[1].xp, before, "credit needs proximity");
    }

    #[test]
    fn leaving_hands_the_party_up_and_empties_it() {
        let mut w = two_players();
        let (ida, idb) = form_party(&mut w);
        // The leader walks out: the first remaining member leads.
        w.handle(addr_n(0), ClientMsg::PartyLeave { seq: 100 });
        assert_eq!(w.players[0].party, 0);
        assert_eq!(w.parties.len(), 1);
        assert_eq!(w.parties[0].leader, idb);
        assert_eq!(w.players[1].party, 1);
        // The last member walks out: the party is gone.
        w.handle(addr_n(1), ClientMsg::PartyLeave { seq: 100 });
        assert!(w.parties.is_empty());
        assert_eq!(w.players[1].party, 0);
        let empty = msgs(&mut w)
            .iter()
            .any(|m| matches!(m, ServerMsg::PartyState { members, .. } if members.is_empty()));
        assert!(empty, "the leaver is told the roster is empty");
        // A stray leave with no party is harmless.
        w.handle(addr_n(0), ClientMsg::PartyLeave { seq: 200 });
        assert!(w.parties.is_empty());
        assert_eq!(w.players[0].id, ida);
    }

    #[test]
    fn only_the_leader_invites_and_the_party_holds_four() {
        let mut w = two_players();
        let (ida, _idb) = form_party(&mut w);
        // Three more faces: two join, the third is one too many.
        for n in 2..=4u16 {
            w.handle(addr_n(n), ClientMsg::Hello { name: format!("p{n}"), class: 1, token: 0, app: [0; 7] });
        }
        let mut sa = 1u32;
        // A member is not the leader: player 1 tries to invite player 2.
        let idc = w.players[2].id;
        let mut sc = 100u32;
        tell(&mut w, 1, &mut sc, |q| ClientMsg::PartyInvite { seq: q, target: idc });
        let refused = msgs(&mut w)
            .iter()
            .any(|m| matches!(m, ServerMsg::Notice { kind: 4, text } if text.contains("Only the party leader")));
        assert!(refused);
        // The leader fills the party to four.
        for n in 2..PARTY_MAX {
            let target = w.players[n].id;
            tell(&mut w, 0, &mut sa, |q| ClientMsg::PartyInvite { seq: q, target });
            w.handle(addr_n(n as u16), ClientMsg::PartyAccept { seq: 1, from: ida });
        }
        assert_eq!(w.parties[0].members.len(), PARTY_MAX);
        w.take_outbox();
        let late = w.players[4].id;
        tell(&mut w, 0, &mut sa, |q| ClientMsg::PartyInvite { seq: q, target: late });
        let full = msgs(&mut w)
            .iter()
            .any(|m| matches!(m, ServerMsg::Notice { kind: 4, text } if text.contains("Your party is full")));
        assert!(full, "a full party cannot take a fifth");
    }
}

