//! Wire protocol shared by server, bots and the Unity client (client/Assets/Scripts/Net/Protocol.cs).
//! Client sends INTENT only. Server owns position, speed, damage, quests, loot: everything.
//! bincode default: little-endian fixed ints, enum tag = u32 variant index, String/Vec = u64 length prefix.
//! Variant ORDER is part of the wire format: append new variants at the end only.

use serde::{Deserialize, Serialize};

pub const MAX_PACKET: usize = 1200;
pub const TICK_HZ: u64 = 20;
/// A snapshot's fixed cost: the variant tag, the tick, and the two list length prefixes. Entries add
/// `PlayerState::WIRE_BYTES` / `MobState::WIRE_BYTES` each.
pub const SNAPSHOT_OVERHEAD: usize = 4 + 8 + 8 + 8;

#[derive(Serialize, Deserialize, Debug, Clone)]
pub enum ClientMsg {
    /// `token`: random 64-bit id the client keeps on its device; it identifies the saved character (0 = no persistence).
    Hello {
        name: String,
        class: u16,
        token: u64,
        /// Chosen appearance: gender, skin tone, hair colour, eye colour, height, build.
        app: [u8; 7],
    },
    /// Movement intent. `seq` must strictly increase; stale/duplicate packets are dropped.
    Input { seq: u32, dir_x: f32, dir_y: f32 },
    /// Attack intent. Server decides range, cooldown, damage, and whether it hits.
    Attack { seq: u32, target: u32 },
    /// Skill cast intent. Server checks class, level, resource, cooldown, range.
    Cast { seq: u32, skill: u16, target: u32 },
    /// Talk to an NPC or use a world node (entity id). Server checks distance.
    Interact { seq: u32, target: u32 },
    /// Accept the quest the player is currently being offered.
    Accept { seq: u32, quest: u16 },
    /// Hand in a finished quest to the NPC the player is talking to.
    TurnIn { seq: u32, quest: u16 },
    /// Hand in a quest that offers a permanent choice (Dialogue action 3). `choice` indexes the offered labels.
    Choose { seq: u32, quest: u16, choice: u8 },
    /// Wear the owned bag piece with instance id `uid`. The server picks the slot (rings and amulets take a free
    /// one) and checks level, class and mastery.
    Equip { seq: u32, uid: u32 },
    /// Take off the item in equipment slot 0..=10.
    Unequip { seq: u32, slot: u8 },
    /// Weapon stance: relaxed = weapon and shield put away (shown to other players through bit 3 of the weapon look byte).
    Stance { seq: u32, relaxed: bool },
    /// Run on or off (hold Shift). The server decides: running needs energy and is slower to start when exhausted.
    Run { seq: u32, on: bool },
    /// Use the consumable whose bag entry carries `uid`.
    UseItem { seq: u32, uid: u32 },
    /// Buy `count` of `item` from trader `npc` (bags 2 to 5 are bought the same way, one at a time, in order).
    Buy { seq: u32, npc: u16, item: u32, count: u16 },
    /// Sell `count` from the bag entry `uid` to trader `npc`.
    Sell { seq: u32, npc: u16, uid: u32, count: u16 },
    /// Ask the job master `npc` to advance the job (the server checks every trial).
    JobAdvance { seq: u32, npc: u16 },
    /// Say something to the zone. The server trims it, drops control characters, caps it at 120 characters and
    /// limits one message per second.
    Chat { seq: u32, text: String },
    /// Ask the Pande `npc` to teach the piece `uid` one more note. The uid finds the piece whether it is worn or
    /// bagged. The server checks the range, the grade, the grain and the fee, burns them, and rolls the outcome itself.
    Attune { seq: u32, npc: u16, uid: u32 },
    /// A Penjaga ritual at `site` (see `content::spirit`). `action`: 0 bind, 1 release, 2 weekly rite.
    /// The server checks the vessel, the people, the site, the range, the out-of-combat window and the grain.
    Spirit { seq: u32, site: u16, action: u8 },
    /// Swap the bag stacks at `from` and `to` (drag and drop between bag cells).
    /// Both indices must name a live stack; the order is saved with the character.
    MoveItem { seq: u32, from: u16, to: u16 },
    /// Ask player `target` (an entity id) to trade. Both must be alive, out of another trade and within reach;
    /// the invitation expires after a few seconds.
    TradeInvite { seq: u32, target: u32 },
    /// Accept the trade invitation from player `from`.
    TradeAccept { seq: u32, from: u32 },
    /// Put the bag entry `uid` on your side of the open trade (worn and quest pieces cannot be offered).
    TradeOffer { seq: u32, uid: u32 },
    /// Take the bag entry `uid` back off your side.
    TradeWithdraw { seq: u32, uid: u32 },
    /// Set the kepeng on your side; the server clamps it to your balance (0 clears it).
    TradeKepeng { seq: u32, amount: u64 },
    /// Lock (`on`) or unlock your side. Both sides locked commits the swap; any later change unlocks both.
    TradeLock { seq: u32, on: bool },
    /// Close the open trade, or decline a pending invitation.
    TradeCancel { seq: u32 },
    /// Ask player `target` to join your party. You are the leader of it if it forms.
    PartyInvite { seq: u32, target: u32 },
    /// Accept `from`'s party invitation.
    PartyAccept { seq: u32, from: u32 },
    /// Leave the party (also answers "no" to a pending invitation).
    PartyLeave { seq: u32 },
    /// Free-form talk to an NPC (entity id, like `Interact`). The server checks range and rate, then hands the
    /// text to the zone's speech layer: today a canned in-character reply, later a language model.
    Ask { seq: u32, npc: u32, text: String },
}

#[derive(Serialize, Deserialize, Debug, Clone, PartialEq)]
pub struct PlayerState {
    pub id: u32,
    pub x: f32,
    pub y: f32,
    pub hp: u16,
    pub max_hp: u16,
    pub level: u8,
    pub class: u8,
    /// What this player visibly wears: head, upper, lower, gloves, boots, weapon, shield.
    /// Each byte is `(family + 1) << 4`; 0 means nothing equipped (default clothes). Families: see content::gear.
    pub look: [u8; 7],
    /// Chosen appearance: gender (0 male, 1 female), skin tone, hair colour, eye colour, height, build.
    pub app: [u8; 7],
}

impl PlayerState {
    /// Bytes this entry adds to a snapshot: no length prefixes, every field is fixed size.
    pub const WIRE_BYTES: usize = 4 + 4 + 4 + 2 + 2 + 1 + 1 + 7 + 7;
}

#[derive(Serialize, Deserialize, Debug, Clone, PartialEq)]
pub struct MobState {
    pub id: u32,
    pub x: f32,
    pub y: f32,
    pub hp: u32,
    pub max_hp: u32,
    pub kind: u16,
    /// Bits 0-1: AI state (0 idle, 1 chasing, 2 attacking, for client animation only). Bits 2-3: boss phase.
    /// Bit 4: enraged. Special kinds (not hostile): 100 = friendly turret, 101 = ground zone (max_hp = radius in
    /// decimeters). Packing phase here keeps a snapshot entry inside its old budget.
    pub state: u8,
}

impl MobState {
    /// Bytes this entry adds to a snapshot: no length prefixes, every field is fixed size.
    pub const WIRE_BYTES: usize = 4 + 4 + 4 + 4 + 4 + 2 + 1;
}

#[derive(Serialize, Deserialize, Debug, Clone, PartialEq)]
pub struct NpcInfo {
    pub id: u32,
    pub name: String,
    pub title: String,
    pub x: f32,
    pub y: f32,
    /// 0 none, 1 quest available (!), 2 quest ready to turn in (?), 3 quest in progress.
    pub marker: u8,
}

#[derive(Serialize, Deserialize, Debug, Clone, PartialEq)]
pub struct NodeInfo {
    pub id: u32,
    pub name: String,
    pub x: f32,
    pub y: f32,
}

#[derive(Serialize, Deserialize, Debug, Clone, PartialEq)]
pub struct LandmarkInfo {
    pub name: String,
    pub x: f32,
    pub y: f32,
    pub radius: f32,
}

#[derive(Serialize, Deserialize, Debug, Clone, PartialEq)]
pub struct MobKindInfo {
    pub kind: u16,
    pub name: String,
    pub level: u8,
    pub boss: bool,
}

#[derive(Serialize, Deserialize, Debug, Clone, PartialEq)]
pub struct SkillInfo {
    pub id: u16,
    pub name: String,
    pub level: u8,
    pub cooldown_ms: u32,
    pub cost: u16,
    pub range: u16,
    /// What the skill needs: 0 nothing (self/area around you), 1 a hostile target, 2 a friendly target (or yourself).
    pub target: u8,
    /// Skill rank 1..=7 (grows with use) and the uses counted so far; `next` is the total uses for the next rank (0 = maximum).
    pub rank: u8,
    pub uses: u32,
    pub next: u32,
}

#[derive(Serialize, Deserialize, Debug, Clone, PartialEq)]
pub struct ItemInfo {
    /// Definition id (`content::story`/`content::gear`).
    pub id: u32,
    /// Per-character instance id of this bag entry (0 for a shop listing, which names no owned piece). Worn slots
    /// (`ServerMsg::Equipment`) carry uids too.
    pub uid: u32,
    pub name: String,
    pub desc: String,
    pub count: u32,
    pub quest_item: bool,
    /// Equipment slot kind (0..=6 exact, 7 ring, 9 amulet) or 255 for none.
    pub slot: u8,
    pub level: u8,
    pub hp: u16,
    pub dmg: u16,
    pub def: u16,
    /// Class bit mask: bit (class id - 1).
    pub classes: u8,
    /// Weapon type (0 knife, 1 sword, 2 bow, 3 gun, 4 mace, 5 staff, 6 special) or 255 when not a weapon.
    pub wtype: u8,
    /// A consumable that can be used from the bag (potions and tonics).
    pub usable: bool,
    /// What a trader pays for one of it (0 = cannot be sold).
    pub sell: u32,
    /// Gear set tier (0..=9) for the attunement cost tables; 0 for anything that is not gear.
    pub tier: u8,
}

#[derive(Serialize, Deserialize, Debug, Clone, PartialEq)]
pub struct ShopItem {
    pub info: ItemInfo,
    pub price: u32,
}

#[derive(Serialize, Deserialize, Debug, Clone)]
pub enum ServerMsg {
    Welcome {
        id: u32,
    },
    Snapshot {
        tick: u64,
        players: Vec<PlayerState>,
        mobs: Vec<MobState>,
    },
    /// Combat result, authoritative. `kill` true when target died. Mob attacks use the mob id as attacker.
    Hit {
        attacker: u32,
        target: u32,
        damage: u32,
        kill: bool,
    },
    /// Quest log entry, authoritative. `status`: 0 active, 1 ready to turn in, 2 completed (remove from log).
    QuestLog {
        quest: u16,
        title: String,
        text: String,
        progress: u32,
        goal: u32,
        status: u8,
        /// World-space target for the current step (the quest-giver when ready to turn in); `radius` 0 means none.
        x: f32,
        y: f32,
        radius: f32,
    },
    /// Your own vitals and progression (sent when something changes).
    SelfState {
        hp: u32,
        max_hp: u32,
        /// FP (force points): the one pool every job spends on skills.
        resource: u32,
        level: u8,
        xp: u32,
        xp_next: u32,
        max_fp: u32,
        /// Energy 0..=100: running costs it, standing still restores it.
        energy: u8,
        /// Job tier 1..=3: 1 base job, 2 specialist, 3 advanced. The client uses it to unlock the kit.
        job_tier: u8,
    },
    /// NPC conversation. `action`: 0 none, 1 Accept `quest`, 2 TurnIn `quest`,
    /// 3 choice: `reward` holds the button labels separated by `|`, answer with `Choose`.
    Dialogue {
        npc: u32,
        speaker: String,
        title: String,
        lines: Vec<String>,
        action: u8,
        quest: u16,
        reward: String,
    },
    /// Text for the message log. `kind`: 0 system, 1 loot, 2 echo (Seruni's tone), 3 level up, 4 warning.
    Notice {
        kind: u8,
        text: String,
    },
    Zone {
        name: String,
        landmarks: Vec<LandmarkInfo>,
        mobs: Vec<MobKindInfo>,
        /// The open-world pit arena in this zone, when it has one.
        arena: Option<ArenaInfo>,
    },
    Npcs {
        npcs: Vec<NpcInfo>,
        nodes: Vec<NodeInfo>,
    },
    Skills {
        skills: Vec<SkillInfo>,
    },
    /// Your items, in chunks that each fit one datagram. `chunk` 0 starts a fresh list; `last` ends it.
    Inventory {
        chunk: u8,
        last: bool,
        items: Vec<ItemInfo>,
    },
    /// Channel progress for node interaction. `secs` 0 means the channel ended (done or interrupted).
    Channel {
        secs: u8,
    },
    /// You died; respawn at the Gate in `respawn_secs`.
    Died {
        respawn_secs: u8,
    },
    /// Worn items by equipment slot (0 head, 1 upper, 2 lower, 3 gloves, 4 boots, 5 weapon, 6 shield, 7-8 rings, 9-10 amulets); 0 = empty.
    Equipment {
        slots: Vec<u32>,
    },
    /// Weapon mastery points per weapon type (see `content::gear::WT_*`); the level is floor(sqrt(points / 10)).
    Mastery {
        points: Vec<u32>,
    },
    /// How many of the five bags (25 slots each) this character owns.
    Bags {
        owned: u8,
    },
    /// The character's kepeng (the money).
    Wallet {
        kepeng: u64,
    },
    /// A trader's stock, a few entries per datagram (names and descriptions are long).
    Shop {
        npc: u16,
        chunk: u8,
        last: bool,
        entries: Vec<ShopItem>,
        /// True for a Vein-smith's counter: the client shows the attunement strip only then.
        pande: bool,
    },
    /// The Level Up Job window: the current job title and tier, what the next step needs and how far the character is.
    Job {
        npc: u16,
        tier: u8,
        title: String,
        next_title: String,
        rows: Vec<JobRow>,
        can_advance: bool,
    },
    /// Characters in this zone by id and display name. On joining you get the whole list, split into chunks that each
    /// fit one datagram (`full` set, `chunk` 0 starts the list, `last` ends it); after that the zone hears one entry at
    /// a time as people come and go, and an entry with an empty name means that id is gone. Names are cosmetic only.
    PlayerNames {
        full: bool,
        chunk: u8,
        last: bool,
        names: Vec<(u32, String)>,
    },
    /// A greeting said in the zone; `from` is the speaker's entity id, `name` their display name.
    Chat {
        from: u32,
        name: String,
        text: String,
    },
    /// The kingdom set worn in the most pieces and what it pays (percentages on the pieces' own totals).
    /// `pieces` 0 means no set is active; `family` is empty then.
    SetBonus {
        family: String,
        pieces: u8,
        hp_pct: u8,
        dmg_pct: u8,
        def_pct: u8,
    },
    /// A snapshot carrying only what changed since the last one this client was sent: `players` and `mobs` hold
    /// entries that are new or different, and `gone` lists ids that left the view (or died) since then. Sent at the
    /// normal update rate; a full `Snapshot` still arrives on join and as a keyframe every few seconds, which is what
    /// repairs anything a dropped datagram left out. A client that gets no message at all for a tick has nothing to
    /// change.
    SnapshotDelta {
        tick: u64,
        players: Vec<PlayerDelta>,
        mobs: Vec<MobDelta>,
        gone: Vec<u32>,
    },
    /// One attunement attempt resolved by the Pande. `result`: 1 held, 2 snapped (grain lost), 3 forgot a grade
    /// (+7 fell to +5), 4 refused (nothing was spent). `grade` is the grade the piece holds afterwards.
    AttuneResult {
        item: u32,
        grade: u8,
        result: u8,
        text: String,
    },
    /// Every grade this character's gear holds: one entry per worn slot (11), then one per bag slot. Zero = +0.
    /// Sent on join and after any inventory, equipment or attunement change.
    Grades {
        equip: Vec<u8>,
        bag: Vec<u8>,
    },
    /// The attunement tables, sent when a Pande is first talked to. Chances, grains and fees are the base figures
    /// (the server scales grains and fees by the target's family tier); `pct` is the stat bonus each grade adds.
    AttuneRules {
        chances: [u8; 8],
        grains: [u8; 8],
        fees: [u32; 8],
        pct: [u8; 8],
    },
    /// Another character's worn grades, in look order (head, upper, lower, gloves, boots, weapon, shield). Sent on
    /// entering view and whenever their worn grades change; observers see the sheen, never a number.
    PlayerGrades {
        id: u32,
        grades: [u8; 7],
    },
    /// The Penjaga slot: `vessel` 0 means empty. `rank` is 0, 1, 3 or 5 (see `content::spirit::rank`);
    /// `ready_secs` is what is left of the ward's cooldown. Sent on join and after any ritual, rank, strain
    /// or bind change.
    SpiritState {
        vessel: u32,
        bond: u8,
        strain: u8,
        bound: bool,
        rank: u8,
        ready_secs: u8,
    },
    /// One ritual resolved. `action` as in `ClientMsg::Spirit`; `result` 1 done, 2 refused (nothing spent).
    SpiritResult {
        action: u8,
        result: u8,
        vessel: u32,
        bond: u8,
        text: String,
    },
    /// The Penjaga rule table, sent on join. `absorb`, `every` and `brand_pct` are the values at rank 1, 3 and 5.
    SpiritRules {
        site: u16,
        bind_grains: u8,
        rebind_grains: u8,
        rite_grains: u8,
        day_cap: u8,
        week_bond: u8,
        absorb: [u8; 3],
        every: [u8; 3],
        brand_pct: [u8; 3],
    },
    /// A visible companion around one player, sent only while its spirit is bound and awake. `vessel` picks the
    /// people's light; rank 0 with vessel 0 means "no companion" (released, sleeping or dormant).
    SpiritAura { id: u32, vessel: u32, rank: u8 },
    /// Someone asks you to trade; answer with `TradeAccept { from }` or `TradeCancel`.
    TradeInvite {
        from: u32,
        name: String,
    },
    /// The trade window, sent to both sides after every change. `mine` and `theirs` list the offered pieces;
    /// `mine_kepeng`/`theirs_kepeng` are the kepeng each side puts in. Locked sides send no changes until the
    /// other side changes something (which unlocks both).
    TradeState {
        with: u32,
        with_name: String,
        mine: Vec<TradeLine>,
        theirs: Vec<TradeLine>,
        mine_kepeng: u64,
        theirs_kepeng: u64,
        mine_ok: bool,
        theirs_ok: bool,
    },
    /// The trade ended. `result` 0 cancelled, 1 completed (the swap happened), 2 refused (`text` says why).
    TradeClosed {
        result: u8,
        text: String,
    },
    /// Someone asks you to join their party; answer with `PartyAccept { from }` or `PartyLeave`.
    PartyInvite {
        from: u32,
        name: String,
    },
    /// The party roster, sent to every member on change and about once a second for HP. An empty `members`
    /// list means you are not in a party.
    PartyState {
        leader: u32,
        members: Vec<PartyMember>,
    },
    /// One line of NPC speech, from the zone's speech layer (LLM). `secs` is how long the line takes to say;
    /// `voice` is an optional clip URL or asset key for TTS, empty when the line is text only. The client drives
    /// the NPC's mouth from the voice when it has it, and from `secs` otherwise.
    Speech {
        npc: u32,
        speaker: String,
        text: String,
        secs: f32,
        voice: String,
    },
    /// A boss wind-up started: draw the ground telegraph now; damage resolves server-side after `ms`.
    /// `shape` 0 circle, 1 box, 2 arc. Positions are centimetres from the world origin.
    MobCast {
        mob: u32,
        shape: u8,
        x: i16,
        y: i16,
        radius: i16,
        ms: u16,
        seq: u16,
    },
}

/// The pit arena a zone announces: centre and radius in metres.
#[derive(Serialize, Deserialize, Debug, Clone, PartialEq)]
pub struct ArenaInfo {
    pub x: f32,
    pub y: f32,
    pub radius: f32,
}

/// One row of `ServerMsg::PartyState`.
#[derive(Serialize, Deserialize, Debug, Clone, PartialEq)]
pub struct PartyMember {
    pub id: u32,
    pub name: String,
    pub hp: u16,
    pub max_hp: u16,
    pub level: u8,
    pub class: u8,
}

/// One offered bag entry inside `ServerMsg::TradeState`: the owner's instance id and what it is.
#[derive(Serialize, Deserialize, Debug, Clone, PartialEq)]
pub struct TradeLine {
    pub uid: u32,
    /// Definition id (`content::story`/`content::gear`).
    pub id: u32,
    pub count: u32,
    pub grade: u8,
}

impl TradeLine {
    /// Bytes on the wire: every field is fixed size.
    pub const WIRE_BYTES: usize = 4 + 4 + 4 + 1;
}

/// One player inside a delta. Positions are whole centimetres (two bytes each, and ±327 m covers the map); the
/// expensive half (`rest`) rides along only when vitals, stance or appearance actually changed, so a player who is
/// merely walking costs eleven bytes instead of thirty-three.
#[derive(Serialize, Deserialize, Debug, Clone, PartialEq)]
pub struct PlayerDelta {
    pub id: u32,
    /// Centimetres from the world origin.
    pub x: i16,
    pub y: i16,
    pub hp: u16,
    pub rest: Option<PlayerRest>,
}

#[derive(Serialize, Deserialize, Debug, Clone, PartialEq)]
pub struct PlayerRest {
    pub max_hp: u16,
    pub level: u8,
    pub class: u8,
    pub look: [u8; 7],
    pub app: [u8; 7],
}

/// One mob inside a delta; `rest` carries max hp, kind and AI state when they changed.
#[derive(Serialize, Deserialize, Debug, Clone, PartialEq)]
pub struct MobDelta {
    pub id: u32,
    /// Centimetres from the world origin.
    pub x: i16,
    pub y: i16,
    pub hp: u32,
    pub rest: Option<MobRest>,
}

#[derive(Serialize, Deserialize, Debug, Clone, PartialEq)]
pub struct MobRest {
    pub max_hp: u32,
    pub kind: u16,
    /// Packed AI state, boss phase and enrage flag; see `MobState::state`.
    pub state: u8,
}

impl PlayerDelta {
    /// Bytes on the wire: fixed part plus `rest` when it is present.
    pub const WIRE_BYTES: usize = 4 + 2 + 2 + 2 + 1;
    pub const REST_BYTES: usize = 2 + 1 + 1 + 7 + 7;
}

impl MobDelta {
    pub const WIRE_BYTES: usize = 4 + 2 + 2 + 4 + 1;
    pub const REST_BYTES: usize = 4 + 2 + 1;
}

#[derive(Serialize, Deserialize, Debug, Clone, PartialEq)]
pub struct JobRow {
    pub label: String,
    pub have: u32,
    pub need: u32,
}

pub fn encode<T: Serialize>(msg: &T) -> Vec<u8> {
    bincode::serialize(msg).expect("serialize")
}

/// Allocation-free encode into a reusable buffer (cleared first). Hot path: use this, not `encode`.
pub fn encode_into<T: Serialize>(msg: &T, buf: &mut Vec<u8>) {
    buf.clear();
    bincode::serialize_into(&mut *buf, msg).expect("serialize");
}

/// Bounded decode: rejects oversized/garbage input instead of trusting it.
pub fn decode<'a, T: Deserialize<'a>>(buf: &'a [u8]) -> Option<T> {
    if buf.len() > MAX_PACKET {
        return None;
    }
    bincode::deserialize(buf).ok()
}

#[cfg(test)]
mod golden {
    //! Wire-format golden bytes. client/Assets/Tests/CodecTests.cs asserts the SAME bytes.
    use super::*;

    fn hex(b: &[u8]) -> String {
        b.iter().map(|x| format!("{x:02x}")).collect()
    }

    #[test]
    fn state_wire_bytes_match_serialization() {
        let p = PlayerState {
            id: 1, x: 2.0, y: 3.0, hp: 4, max_hp: 5, level: 6, class: 7, look: [0; 7], app: [0; 7],
        };
        assert_eq!(
            bincode::serialize(&p).unwrap().len(),
            PlayerState::WIRE_BYTES,
            "snapshot sizing assumes a fixed player entry"
        );
        let m = MobState { id: 1, x: 2.0, y: 3.0, hp: 4, max_hp: 5, kind: 6, state: 7 };
        assert_eq!(
            bincode::serialize(&m).unwrap().len(),
            MobState::WIRE_BYTES,
            "snapshot sizing assumes a fixed mob entry"
        );
    }

    #[test]
    fn spirit_goldens() {
        assert_eq!(
            hex(&encode(&ClientMsg::Spirit { seq: 7, site: 1, action: 0 })),
            concat!("12000000", "07000000", "0100", "00")
        );
        assert_eq!(
            hex(&encode(&ServerMsg::SpiritState {
                vessel: 9206,
                bond: 63,
                strain: 2,
                bound: true,
                rank: 3,
                ready_secs: 12,
            })),
            concat!("1b000000", "f6230000", "3f", "02", "01", "03", "0c")
        );
        assert_eq!(
            hex(&encode(&ServerMsg::SpiritResult {
                action: 2,
                result: 1,
                vessel: 9206,
                bond: 63,
                text: "ok".into(),
            })),
            concat!("1c000000", "02", "01", "f6230000", "3f", "0200000000000000", "6f6b")
        );
        assert_eq!(
            hex(&encode(&ServerMsg::SpiritRules {
                site: 1,
                bind_grains: 2,
                rebind_grains: 1,
                rite_grains: 1,
                day_cap: 20,
                week_bond: 15,
                absorb: [25, 35, 45],
                every: [4, 3, 3],
                brand_pct: [10, 10, 15],
            })),
            concat!("1d000000", "0100", "02", "01", "01", "14", "0f", "19232d", "040303", "0a0a0f")
        );
        assert_eq!(
            hex(&encode(&ServerMsg::SpiritAura {
                id: 1,
                vessel: 9206,
                rank: 3,
            })),
            concat!("1e000000", "01000000", "f6230000", "03")
        );
        // The largest rule packet still fits one datagram with room for the enum tag and a little jitter.
        assert!(bincode::serialize(&ServerMsg::SpiritRules {
            site: u16::MAX,
            bind_grains: u8::MAX,
            rebind_grains: u8::MAX,
            rite_grains: u8::MAX,
            day_cap: u8::MAX,
            week_bond: u8::MAX,
            absorb: [u8::MAX; 3],
            every: [u8::MAX; 3],
            brand_pct: [u8::MAX; 3],
        })
        .unwrap()
        .len()
            <= MAX_PACKET);
    }

    #[test]
    fn delta_mob_golden() {
        assert_eq!(
            hex(&encode(&ServerMsg::SnapshotDelta {
                tick: 7,
                players: Vec::new(),
                mobs: vec![MobDelta {
                    id: 9,
                    x: 100,
                    y: -200,
                    hp: 80,
                    rest: Some(MobRest {
                        max_hp: 120,
                        kind: 3,
                        state: 1,
                    }),
                }],
                gone: Vec::new(),
            })),
            "16000000".to_string()
                + "0700000000000000"
                + "0000000000000000"
                + "0100000000000000"
                + "09000000"
                + "6400"
                + "38ff"
                + "50000000"
                + "01"
                + "78000000"
                + "0300"
                + "01"
                + "0000000000000000"
        );
    }

    #[test]
    fn client_messages_golden() {
        assert_eq!(
            hex(&encode(&ClientMsg::Hello {
                name: "ab".into(),
                class: 1,
                token: 7,
                app: [1, 2, 3, 4, 5, 6, 7]
            })),
            "00000000020000000000000061620100".to_string() + "0700000000000000" + "01020304050607"
        );
        assert_eq!(
            hex(&encode(&ClientMsg::Input {
                seq: 7,
                dir_x: 1.0,
                dir_y: -1.0
            })),
            "0100000007000000".to_string() + "0000803f000080bf"
        );
        assert_eq!(
            hex(&encode(&ClientMsg::Attack { seq: 2, target: 9 })),
            "020000000200000009000000"
        );
        assert_eq!(
            hex(&encode(&ClientMsg::Cast {
                seq: 3,
                skill: 101,
                target: 1000001
            })),
            "03000000030000006500".to_string() + "41420f00"
        );
        assert_eq!(
            hex(&encode(&ClientMsg::Interact {
                seq: 4,
                target: 3000001
            })),
            "04000000".to_string() + "04000000" + "c1c62d00"
        );
        assert_eq!(
            hex(&encode(&ClientMsg::Accept {
                seq: 5,
                quest: 1001
            })),
            "05000000".to_string() + "05000000" + "e903"
        );
        assert_eq!(
            hex(&encode(&ClientMsg::TurnIn {
                seq: 6,
                quest: 1002
            })),
            "06000000".to_string() + "06000000" + "ea03"
        );
        assert_eq!(
            hex(&encode(&ClientMsg::Choose {
                seq: 7,
                quest: 2004,
                choice: 1
            })),
            "07000000".to_string() + "07000000" + "d407" + "01"
        );
        assert_eq!(
            hex(&encode(&ClientMsg::Equip {
                seq: 8,
                uid: 10001
            })),
            "08000000".to_string() + "08000000" + "11270000"
        );
        assert_eq!(
            hex(&encode(&ClientMsg::Unequip { seq: 9, slot: 7 })),
            "09000000".to_string() + "09000000" + "07"
        );
        assert_eq!(
            hex(&encode(&ClientMsg::Stance {
                seq: 3,
                relaxed: true
            })),
            "0a000000".to_string() + "03000000" + "01"
        );
        assert_eq!(hex(&encode(&ClientMsg::Run { seq: 4, on: true })), "0b000000".to_string() + "04000000" + "01");
        assert_eq!(hex(&encode(&ClientMsg::UseItem { seq: 5, uid: 9 })), "0c000000".to_string() + "05000000" + "09000000");
        assert_eq!(hex(&encode(&ClientMsg::Buy { seq: 6, npc: 11, item: 9501, count: 3 })), "0d000000".to_string() + "06000000" + "0b00" + "1d250000" + "0300");
        assert_eq!(hex(&encode(&ClientMsg::Sell { seq: 7, npc: 12, uid: 4, count: 2 })), "0e000000".to_string() + "07000000" + "0c00" + "04000000" + "0200");
        assert_eq!(
            hex(&encode(&ClientMsg::Attune {
                seq: 7,
                npc: 13,
                uid: 5
            })),
            "11000000".to_string() + "07000000" + "0d00" + "05000000"
        );
        assert_eq!(
            hex(&encode(&ClientMsg::MoveItem { seq: 10, from: 3, to: 8 })),
            "13000000".to_string() + "0a000000" + "0300" + "0800"
        );
        // Trade (docs/design/trade.md): appended variants, so their tags sit after MoveItem (0x13).
        assert_eq!(
            hex(&encode(&ClientMsg::TradeInvite { seq: 11, target: 1_000_002 })),
            "14000000".to_string() + "0b000000" + "42420f00"
        );
        assert_eq!(
            hex(&encode(&ClientMsg::TradeAccept { seq: 17, from: 1_000_002 })),
            "15000000".to_string() + "11000000" + "42420f00"
        );
        assert_eq!(
            hex(&encode(&ClientMsg::TradeOffer { seq: 12, uid: 9001 })),
            "16000000".to_string() + "0c000000" + "29230000"
        );
        assert_eq!(
            hex(&encode(&ClientMsg::TradeWithdraw { seq: 16, uid: 7 })),
            "17000000".to_string() + "10000000" + "07000000"
        );
        assert_eq!(
            hex(&encode(&ClientMsg::TradeKepeng { seq: 13, amount: 250 })),
            "18000000".to_string() + "0d000000" + "fa00000000000000"
        );
        assert_eq!(
            hex(&encode(&ClientMsg::TradeLock { seq: 14, on: true })),
            "19000000".to_string() + "0e000000" + "01"
        );
        assert_eq!(
            hex(&encode(&ClientMsg::TradeCancel { seq: 15 })),
            "1a000000".to_string() + "0f000000"
        );
        // Party (docs/design/party.md): appended after TradeCancel, tags 0x1b..0x1d.
        assert_eq!(
            hex(&encode(&ClientMsg::PartyInvite { seq: 11, target: 1_000_002 })),
            "1b000000".to_string() + "0b000000" + "42420f00"
        );
        assert_eq!(
            hex(&encode(&ClientMsg::PartyAccept { seq: 17, from: 1_000_002 })),
            "1c000000".to_string() + "11000000" + "42420f00"
        );
        assert_eq!(
            hex(&encode(&ClientMsg::PartyLeave { seq: 18 })),
            "1d000000".to_string() + "12000000"
        );
        // NPC free talk (docs/design/npc-llm.md): appended after PartyLeave, tag 0x1e.
        assert_eq!(
            hex(&encode(&ClientMsg::Ask {
                seq: 9,
                npc: 3_000_001,
                text: "hi".into()
            })),
            "1e000000".to_string() + "09000000" + "c1c62d00" + "0200000000000000" + "6869"
        );
    }

    #[test]
    fn server_messages_golden() {
        assert_eq!(
            hex(&encode(&ServerMsg::Welcome { id: 5 })),
            "0000000005000000"
        );
        assert_eq!(
            hex(&encode(&ServerMsg::PlayerNames {
                full: true,
                chunk: 0,
                last: true,
                names: vec![(5, "ab".into())]
            })),
            "1300000001000101000000000000000500000002000000000000006162"
        );
        assert_eq!(
            hex(&encode(&ServerMsg::Chat {
                from: 5,
                name: "ab".into(),
                text: "hi".into()
            })),
            "14000000050000000200000000000000616202000000000000006869"
        );
        assert_eq!(
            hex(&encode(&ServerMsg::SetBonus {
                family: "Ku".into(),
                pieces: 3,
                hp_pct: 5,
                dmg_pct: 5,
                def_pct: 0
            })),
            "1500000002000000000000004b7503050500"
        );
        // Trade: tags 0x1f, 0x20, 0x21 after SpiritAura.
        assert_eq!(
            hex(&encode(&ServerMsg::TradeInvite {
                from: 5,
                name: "ab".into()
            })),
            "1f0000000500000002000000000000006162"
        );
        assert_eq!(
            hex(&encode(&ServerMsg::TradeState {
                with: 5,
                with_name: "ab".into(),
                mine: vec![],
                theirs: vec![],
                mine_kepeng: 100,
                theirs_kepeng: 0,
                mine_ok: false,
                theirs_ok: true
            })),
            "20000000".to_string() + "05000000" + "02000000000000006162"
                + "0000000000000000" + "0000000000000000" + "6400000000000000" + "0000000000000000" + "00" + "01"
        );
        assert_eq!(
            hex(&encode(&ServerMsg::TradeState {
                with: 5,
                with_name: "ab".into(),
                mine: vec![TradeLine { uid: 9001, id: 10_001, count: 2, grade: 3 }],
                theirs: vec![],
                mine_kepeng: 0,
                theirs_kepeng: 0,
                mine_ok: true,
                theirs_ok: true
            })),
            "20000000".to_string() + "05000000" + "02000000000000006162"
                + "0100000000000000" + "29230000" + "11270000" + "02000000" + "03"
                + "0000000000000000" + "0000000000000000" + "0000000000000000" + "01" + "01"
        );
        assert_eq!(
            hex(&encode(&ServerMsg::TradeClosed {
                result: 1,
                text: "ok".into()
            })),
            "21000000".to_string() + "01" + "02000000000000006f6b"
        );
        // Party: tags 0x22, 0x23.
        assert_eq!(
            hex(&encode(&ServerMsg::PartyInvite {
                from: 5,
                name: "ab".into()
            })),
            "22000000".to_string() + "05000000" + "02000000000000006162"
        );
        assert_eq!(
            hex(&encode(&ServerMsg::PartyState {
                leader: 5,
                members: vec![
                    PartyMember { id: 5, name: "ab".into(), hp: 120, max_hp: 200, level: 9, class: 2 },
                    PartyMember { id: 7, name: "cd".into(), hp: 15, max_hp: 40, level: 3, class: 4 },
                ]
            })),
            "23000000".to_string()
                + "05000000"
                + "0200000000000000"
                + "05000000" + "0200000000000000" + "6162" + "7800" + "c800" + "09" + "02"
                + "07000000" + "0200000000000000" + "6364" + "0f00" + "2800" + "03" + "04"
        );
        // An empty roster is how the client learns it is no longer in a party.
        assert_eq!(
            hex(&encode(&ServerMsg::PartyState { leader: 0, members: vec![] })),
            "23000000000000000000000000000000"
        );
        // NPC speech (docs/design/npc-llm.md): appended after PartyState, tag 0x24.
        assert_eq!(
            hex(&encode(&ServerMsg::Speech {
                npc: 3_000_001,
                speaker: "ab".into(),
                text: "hi".into(),
                secs: 1.5,
                voice: String::new()
            })),
            "24000000".to_string()
                + "c1c62d00"
                + "0200000000000000" + "6162"
                + "0200000000000000" + "6869"
                + "0000c03f"
                + "0000000000000000"
        );
        assert_eq!(
            hex(&encode(&ServerMsg::SnapshotDelta {
                tick: 3,
                players: vec![PlayerDelta {
                    id: 1,
                    x: 200,
                    y: 300,
                    hp: 4,
                    rest: Some(PlayerRest {
                        max_hp: 5,
                        level: 6,
                        class: 7,
                        look: [0; 7],
                        app: [0; 7],
                    }),
                }],
                mobs: Vec::new(),
                gone: vec![9, 10],
            })),
            "160000000300000000000000".to_string()
                + "0100000000000000"
                + "01000000"
                + "c800"
                + "2c01"
                + "0400"
                + "01"
                + "0500"
                + "06"
                + "07"
                + "00000000000000"
                + "00000000000000"
                + "0000000000000000"
                + "0200000000000000"
                + "09000000"
                + "0a000000"
        );
    }

    #[test]
    fn attune_messages_golden() {
        assert_eq!(
            hex(&encode(&ServerMsg::AttuneResult {
                item: 10001,
                grade: 5,
                result: 1,
                text: "ok".into()
            })),
            "17000000".to_string()
                + "11270000"
                + "05"
                + "01"
                + "0200000000000000"
                + "6f6b"
        );
        let grades = ServerMsg::Grades {
            equip: vec![1, 0],
            bag: vec![3],
        };
        assert_eq!(
            hex(&encode(&grades)),
            "18000000".to_string()
                + "0200000000000000"
                + "0100"
                + "0100000000000000"
                + "03"
        );
        assert!(
            encode(&grades).len() <= MAX_PACKET,
            "grades for 11 worn and 125 bag slots fit one datagram"
        );
        assert_eq!(
            hex(&encode(&ServerMsg::AttuneRules {
                chances: [0, 100, 100, 100, 100, 60, 40, 25],
                grains: [0, 1, 1, 2, 2, 3, 4, 6],
                fees: [0, 40, 80, 140, 220, 380, 650, 1100],
                pct: [0, 4, 8, 12, 16, 20, 25, 30],
            })),
            "19000000".to_string()
                + "00646464643c2819"
                + "0001010202030406"
                + "0000000028000000500000008c000000dc0000007c0100008a0200004c040000"
                + "0004080c1014191e"
        );
        assert_eq!(
            hex(&encode(&ServerMsg::PlayerGrades {
                id: 5,
                grades: [0; 7]
            })),
            "1a000000".to_string() + "05000000" + "00000000000000"
        );
    }

    #[test]
    fn story_messages_golden() {
        assert_eq!(
            hex(&encode(&ServerMsg::QuestLog {
                quest: 1001,
                title: "A".into(),
                text: "B".into(),
                progress: 3,
                goal: 5,
                status: 1,
                x: 12.5,
                y: -4.0,
                radius: 6.0
            })),
            "03000000".to_string()
                + "e903"
                + "0100000000000000"
                + "41"
                + "0100000000000000"
                + "42"
                + "03000000"
                + "05000000"
                + "01"
                + "00004841"
                + "000080c0"
                + "0000c040"
        );
        assert_eq!(
            hex(&encode(&ServerMsg::SelfState {
                hp: 100,
                max_hp: 120,
                resource: 50,
                level: 2,
                xp: 130,
                xp_next: 260,
                max_fp: 104,
                energy: 77,
                job_tier: 2
            })),
            "04000000".to_string()
                + "64000000"
                + "78000000"
                + "32000000"
                + "02"
                + "82000000"
                + "04010000"
                + "68000000"
                + "4d"
                + "02"
        );
        assert_eq!(
            hex(&encode(&ServerMsg::Dialogue {
                npc: 3000001,
                speaker: "A".into(),
                title: "T".into(),
                lines: vec!["hi".into()],
                action: 1,
                quest: 1001,
                reward: "R".into()
            })),
            "05000000".to_string()
                + "c1c62d00"
                + "0100000000000000"
                + "41"
                + "0100000000000000"
                + "54"
                + "0100000000000000"
                + "0200000000000000"
                + "6869"
                + "01"
                + "e903"
                + "0100000000000000"
                + "52"
        );
        assert_eq!(
            hex(&encode(&ServerMsg::Notice {
                kind: 2,
                text: "x".into()
            })),
            "06000000".to_string() + "02" + "0100000000000000" + "78"
        );
        assert_eq!(hex(&encode(&ServerMsg::Channel { secs: 10 })), "0b0000000a");
        assert_eq!(
            hex(&encode(&ServerMsg::Died { respawn_secs: 3 })),
            "0c00000003"
        );
        assert_eq!(
            hex(&encode(&ServerMsg::Equipment { slots: vec![1, 2] })),
            "0d000000".to_string() + "0200000000000000" + "01000000" + "02000000"
        );
        assert_eq!(hex(&encode(&ServerMsg::Bags { owned: 2 })), "0f000000".to_string() + "02");
        assert_eq!(hex(&encode(&ClientMsg::JobAdvance { seq: 8, npc: 13 })), "0f000000".to_string() + "08000000" + "0d00");
        assert_eq!(hex(&encode(&ServerMsg::Wallet { kepeng: 300 })), "10000000".to_string() + "2c01000000000000");
        assert_eq!(
            hex(&encode(&ServerMsg::Mastery {
                points: vec![10, 0]
            })),
            "0e000000".to_string() + "0200000000000000" + "0a000000" + "00000000"
        );
        let item = ItemInfo {
            id: 10001,
            uid: 9,
            name: "N".into(),
            desc: "D".into(),
            count: 1,
            quest_item: false,
            slot: 1,
            level: 4,
            hp: 22,
            dmg: 0,
            def: 6,
            classes: 7,
            wtype: 3,
            usable: true,
            sell: 5,
            tier: 2,
        };
        assert_eq!(
            hex(&encode(&ServerMsg::Inventory {
                chunk: 0,
                last: true,
                items: vec![item]
            })),
            "0a000000".to_string()
                + "00"
                + "01"
                + "0100000000000000"
                + "11270000"
                + "09000000"
                + "0100000000000000"
                + "4e"
                + "0100000000000000"
                + "44"
                + "01000000"
                + "00"
                + "01"
                + "04"
                + "1600"
                + "0000"
                + "0600"
                + "07"
                + "03"
                + "01"
                + "05000000"
                + "02"
        );
    }

    #[test]
    fn world_info_golden() {
        assert_eq!(
            hex(&encode(&ServerMsg::Npcs {
                npcs: vec![NpcInfo {
                    id: 3000001,
                    name: "A".into(),
                    title: "T".into(),
                    x: 1.0,
                    y: 2.0,
                    marker: 1
                }],
                nodes: vec![]
            })),
            "08000000".to_string()
                + "0100000000000000"
                + "c1c62d00"
                + "0100000000000000"
                + "41"
                + "0100000000000000"
                + "54"
                + "0000803f"
                + "00000040"
                + "01"
                + "0000000000000000"
        );
        assert_eq!(
            hex(&encode(&ServerMsg::Skills {
                skills: vec![SkillInfo {
                    id: 101,
                    name: "R".into(),
                    level: 1,
                    cooldown_ms: 1500,
                    cost: 10,
                    range: 25,
                    target: 1,
                    rank: 2,
                    uses: 35,
                    next: 90
                }]
            })),
            "09000000".to_string()
                + "0100000000000000"
                + "6500"
                + "0100000000000000"
                + "52"
                + "01"
                + "dc050000"
                + "0a00"
                + "1900"
                + "01"
                + "02"
                + "23000000"
                + "5a000000"
        );
    }

    #[test]
    fn largest_expected_packets_fit_one_datagram() {
        // Snapshot at the view caps must fit: this is what interest management guarantees.
        let snap = ServerMsg::Snapshot {
            tick: u64::MAX,
            players: vec![
                PlayerState {
                    id: 1,
                    x: 0.0,
                    y: 0.0,
                    hp: 1,
                    max_hp: 1,
                    level: 1,
                    class: 1,
                    look: [0x11; 7],
                    app: [0; 7]
                };
                18
            ],
            mobs: vec![
                MobState {
                    id: 1,
                    x: 0.0,
                    y: 0.0,
                    hp: 1,
                    max_hp: 1,
                    kind: 1,
                    state: 0
                };
                24
            ],
        };
        assert!(
            encode(&snap).len() <= MAX_PACKET,
            "snapshot {} bytes",
            encode(&snap).len()
        );
    }

    #[test]
    fn decode_rejects_garbage_and_oversize() {
        assert!(decode::<ClientMsg>(&[0xff; 8]).is_none());
        assert!(decode::<ClientMsg>(&vec![0u8; MAX_PACKET + 1]).is_none());
    }
}
