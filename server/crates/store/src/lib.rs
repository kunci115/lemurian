//! Character persistence. A character is identified by the client's random 64-bit token (no login yet, see
//! docs/PROGRESS.md: accounts come before release). The world never waits on the database: the gameserver talks
//! to a `Store` from a background task and only ever sees finished loads.

use serde::{Deserialize, Serialize};
use std::collections::HashMap;
use std::sync::Mutex;

/// Bumped 10 -> 11 when every bag entry gained an instance uid, so two copies of one definition keep their own
/// grade and identity through save/load (`docs/design/item-instances.md`). Version-10 saves (no uids) and the
/// three layouts before it are still read; a save with no uids is given them in list order on load. Version 7
/// (no grades at all) was dropped when version 11 moved the four-version read window.
pub const SAVE_VERSION: u8 = 11;

/// The one bound spirit beside the eleven worn slots. The vessel item itself stays in the bag; this is only the
/// relationship (and never a second copy of the item).
#[derive(Serialize, Deserialize, Debug, Clone, Copy, Default, PartialEq)]
pub struct SpiritSave {
    pub vessel: u32,
    pub bond: u8,
    pub strain: u8,
    pub bound: bool,
    /// Bara's direct-hit counter; harmless to restart at 0.
    pub counter: u8,
}

/// Everything about a character that must survive a restart. Quest progress in flight is not saved yet
/// (finished quests and flags are), see docs/PROGRESS.md.
#[derive(Serialize, Deserialize, Debug, Clone, PartialEq, Default)]
pub struct SaveData {
    pub version: u8,
    pub class: u16,
    pub level: u32,
    pub xp: u32,
    pub x: f32,
    pub y: f32,
    /// Bag slots: id, count, the attunement grade the piece holds (0 = +0), and its instance uid (never 0).
    pub items: Vec<(u32, u32, u8, u32)>,
    /// Worn pieces by equipment slot: definition id, instance uid of the bag copy worn, grade
    /// (0 = empty slot, grade 0 = +0). The definition id keeps every combat/look path unchanged.
    pub equipment: Vec<(u32, u32, u8)>,
    /// Next instance id to hand out; always above every uid in `items`.
    pub next_uid: u32,
    pub mastery: Vec<u32>,
    pub done: Vec<u16>,
    pub flags: Vec<String>,
    pub relaxed: bool,
    pub app: [u8; 7],
    pub bags: u8,
    pub kepeng: u64,
    pub skill_uses: Vec<u32>,
    pub job_tier: u8,
    pub job_branch: u8,
    pub road_kills: u32,
    /// The zone the character was last in (so the next login starts in the outpost, not at the hub).
    pub zone: u8,
    /// Vein mining drawn today: day number (Unix days) and grains. A different day resets the count on login.
    pub grain_day: (u32, u16),
    /// The bound Penjaga, if any. `None` means the slot is empty (the mustika may still sit in the bag).
    pub spirit: Option<SpiritSave>,
    /// Bond gained from kills today (day number and amount); per account, like `grain_day`.
    pub spirit_day: (u32, u16),
    /// `day_number() / 7` of the last weekly rite, so the rite is once per week.
    pub spirit_week: u32,
    /// The character's display name. Not part of the bincode blob (kept in its own column so version-7 saves
    /// keep loading); the store fills it back in on load.
    #[serde(skip)]
    pub name: String,
}

#[derive(Debug)]
pub struct StoreError(pub String);

impl std::fmt::Display for StoreError {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        write!(f, "{}", self.0)
    }
}

impl std::error::Error for StoreError {}

/// Gives every pre-version-11 bag entry a uid, in list order, and pairs each worn definition with the first bag
/// copy of that definition no other slot claims. This is the migration: each old piece becomes a distinct
/// instance, so two identical swords stop sharing a grade. Returns (items, equipment, next uid).
fn with_uids(
    items: Vec<(u32, u32, u8)>,
    equipment: Vec<(u32, u8)>,
) -> (Vec<(u32, u32, u8, u32)>, Vec<(u32, u32, u8)>, u32) {
    let items: Vec<(u32, u32, u8, u32)> = items
        .into_iter()
        .enumerate()
        .map(|(i, (id, n, g))| (id, n, g, i as u32 + 1))
        .collect();
    let mut claimed = vec![false; items.len()];
    let equipment = equipment
        .into_iter()
        .map(|(id, g)| {
            if id == 0 {
                return (0, 0, 0);
            }
            let at = items.iter().enumerate().position(|(i, (d, ..))| *d == id && !claimed[i]);
            match at {
                Some(i) => {
                    claimed[i] = true;
                    (id, items[i].3, g)
                }
                // No bag copy to wear: the gameserver drops the slot on load rather than invent an item.
                None => (id, 0, g),
            }
        })
        .collect();
    let next_uid = items.len() as u32 + 1;
    (items, equipment, next_uid)
}

/// The layout as it was at `SAVE_VERSION` 10: bag entries `(id, count, grade)` and worn slots `(id, grade)`, with
/// no instance identity. Read once, on the first login after the upgrade, and given uids in list order.
#[derive(Serialize, Deserialize, Debug, Clone)]
struct SaveV10 {
    version: u8,
    class: u16,
    level: u32,
    xp: u32,
    x: f32,
    y: f32,
    items: Vec<(u32, u32, u8)>,
    equipment: Vec<(u32, u8)>,
    mastery: Vec<u32>,
    done: Vec<u16>,
    flags: Vec<String>,
    relaxed: bool,
    app: [u8; 7],
    bags: u8,
    kepeng: u64,
    skill_uses: Vec<u32>,
    job_tier: u8,
    job_branch: u8,
    road_kills: u32,
    zone: u8,
    grain_day: (u32, u16),
    spirit: Option<SpiritSave>,
    spirit_day: (u32, u16),
    spirit_week: u32,
}

impl From<SaveV10> for SaveData {
    fn from(old: SaveV10) -> SaveData {
        let (items, equipment, next_uid) = with_uids(old.items, old.equipment);
        SaveData {
            version: SAVE_VERSION,
            class: old.class,
            level: old.level,
            xp: old.xp,
            x: old.x,
            y: old.y,
            items,
            equipment,
            next_uid,
            mastery: old.mastery,
            done: old.done,
            flags: old.flags,
            relaxed: old.relaxed,
            app: old.app,
            bags: old.bags,
            kepeng: old.kepeng,
            skill_uses: old.skill_uses,
            job_tier: old.job_tier,
            job_branch: old.job_branch,
            road_kills: old.road_kills,
            zone: old.zone,
            grain_day: old.grain_day,
            spirit: old.spirit,
            spirit_day: old.spirit_day,
            spirit_week: old.spirit_week,
            name: String::new(),
        }
    }
}

/// The layout as it was at `SAVE_VERSION` 8: everything current except the mining tally, which starts empty.
#[derive(Serialize, Deserialize, Debug, Clone)]
struct SaveV8 {
    version: u8,
    class: u16,
    level: u32,
    xp: u32,
    x: f32,
    y: f32,
    items: Vec<(u32, u32, u8)>,
    equipment: Vec<(u32, u8)>,
    mastery: Vec<u32>,
    done: Vec<u16>,
    flags: Vec<String>,
    relaxed: bool,
    app: [u8; 7],
    bags: u8,
    kepeng: u64,
    skill_uses: Vec<u32>,
    job_tier: u8,
    job_branch: u8,
    road_kills: u32,
    zone: u8,
}

impl From<SaveV8> for SaveData {
    fn from(old: SaveV8) -> SaveData {
        let (items, equipment, next_uid) = with_uids(old.items, old.equipment);
        SaveData {
            version: SAVE_VERSION,
            class: old.class,
            level: old.level,
            xp: old.xp,
            x: old.x,
            y: old.y,
            items,
            equipment,
            next_uid,
            mastery: old.mastery,
            done: old.done,
            flags: old.flags,
            relaxed: old.relaxed,
            app: old.app,
            bags: old.bags,
            kepeng: old.kepeng,
            skill_uses: old.skill_uses,
            job_tier: old.job_tier,
            job_branch: old.job_branch,
            road_kills: old.road_kills,
            zone: old.zone,
            grain_day: (0, 0),
            spirit: None,
            spirit_day: (0, 0),
            spirit_week: 0,
            name: String::new(),
        }
    }
}

/// The layout as it was at `SAVE_VERSION` 9: everything current except the three spirit fields. A version-9
/// character keeps its mustika in the bag (worn gear already has a bag copy), the slot simply starts empty.
#[derive(Serialize, Deserialize, Debug, Clone)]
struct SaveV9 {
    version: u8,
    class: u16,
    level: u32,
    xp: u32,
    x: f32,
    y: f32,
    items: Vec<(u32, u32, u8)>,
    equipment: Vec<(u32, u8)>,
    mastery: Vec<u32>,
    done: Vec<u16>,
    flags: Vec<String>,
    relaxed: bool,
    app: [u8; 7],
    bags: u8,
    kepeng: u64,
    skill_uses: Vec<u32>,
    job_tier: u8,
    job_branch: u8,
    road_kills: u32,
    zone: u8,
    grain_day: (u32, u16),
}

impl From<SaveV9> for SaveData {
    fn from(old: SaveV9) -> SaveData {
        let (items, equipment, next_uid) = with_uids(old.items, old.equipment);
        SaveData {
            version: SAVE_VERSION,
            class: old.class,
            level: old.level,
            xp: old.xp,
            x: old.x,
            y: old.y,
            items,
            equipment,
            next_uid,
            mastery: old.mastery,
            done: old.done,
            flags: old.flags,
            relaxed: old.relaxed,
            app: old.app,
            bags: old.bags,
            kepeng: old.kepeng,
            skill_uses: old.skill_uses,
            job_tier: old.job_tier,
            job_branch: old.job_branch,
            road_kills: old.road_kills,
            zone: old.zone,
            grain_day: old.grain_day,
            spirit: None,
            spirit_day: (0, 0),
            spirit_week: 0,
            name: String::new(),
        }
    }
}

/// Decodes a stored blob, accepting the current version and the three before it. `None` means "not a save we know":
/// the caller logs the version and treats the character as absent.
fn decode_save(bytes: &[u8]) -> Result<Option<SaveData>, StoreError> {
    // The version byte comes first, so an old layout is recognised before decoding it.
    match bytes.first() {
        Some(&SAVE_VERSION) => bincode::deserialize(bytes)
            .map(Some)
            .map_err(|e| StoreError(format!("corrupt save: {e}"))),
        Some(&10) => bincode::deserialize::<SaveV10>(bytes)
            .map(|old| Some(old.into()))
            .map_err(|e| StoreError(format!("corrupt version-10 save: {e}"))),
        Some(&9) => bincode::deserialize::<SaveV9>(bytes)
            .map(|old| Some(old.into()))
            .map_err(|e| StoreError(format!("corrupt version-9 save: {e}"))),
        Some(&8) => bincode::deserialize::<SaveV8>(bytes)
            .map(|old| Some(old.into()))
            .map_err(|e| StoreError(format!("corrupt version-8 save: {e}"))),
        _ => Ok(None),
    }
}

#[derive(Default)]
pub struct Mem {
    chars: Mutex<HashMap<u64, Vec<u8>>>,
    /// Display name per character, held beside the blob because `SaveData::name` is not serialized.
    names: Mutex<HashMap<u64, String>>,
    accounts: Mutex<HashMap<String, (String, u64)>>,
}

/// A login: unique email, the argon2 hash of the password, and the character token this account owns.
#[derive(Debug, Clone, PartialEq)]
pub struct Account {
    pub email: String,
    pub pw_hash: String,
    pub char_token: u64,
}

#[derive(Debug, PartialEq)]
pub enum CreateResult {
    Created,
    EmailTaken,
}

pub enum Store {
    /// Tests and runs without a database.
    Memory(Mem),
    Postgres(tokio_postgres::Client),
}

impl Store {
    pub fn memory() -> Store {
        Store::Memory(Mem::default())
    }

    /// Connects, spawns the connection driver and makes sure the table exists.
    pub async fn connect(url: &str) -> Result<Store, StoreError> {
        // A hung database (Docker proxy accepting, Postgres silent) must not hang the server: give up after 5 s and run without persistence.
        let (client, conn) = tokio::time::timeout(
            std::time::Duration::from_secs(5),
            tokio_postgres::connect(url, tokio_postgres::NoTls),
        )
        .await
        .map_err(|_| StoreError("connect timed out after 5 s".into()))?
        .map_err(|e| StoreError(e.to_string()))?;
        tokio::spawn(async move {
            if let Err(e) = conn.await {
                tracing::error!("postgres connection ended: {e}");
            }
        });
        client
            .batch_execute(
                "CREATE TABLE IF NOT EXISTS characters (
                    token BIGINT PRIMARY KEY,
                    class SMALLINT NOT NULL,
                    level INT NOT NULL,
                    data BYTEA NOT NULL,
                    name TEXT NOT NULL DEFAULT '',
                    updated_at TIMESTAMPTZ NOT NULL DEFAULT now()
                );
                ALTER TABLE characters ADD COLUMN IF NOT EXISTS name TEXT NOT NULL DEFAULT '';
                CREATE TABLE IF NOT EXISTS accounts (
                    email TEXT PRIMARY KEY,
                    pw_hash TEXT NOT NULL,
                    char_token BIGINT NOT NULL UNIQUE,
                    created_at TIMESTAMPTZ NOT NULL DEFAULT now()
                )",
            )
            .await
            .map_err(|e| StoreError(e.to_string()))?;
        Ok(Store::Postgres(client))
    }

    pub async fn load(&self, token: u64) -> Result<Option<SaveData>, StoreError> {
        let (bytes, name): (Option<Vec<u8>>, String) = match self {
            Store::Memory(m) => (
                m.chars.lock().unwrap().get(&token).cloned(),
                m.names.lock().unwrap().get(&token).cloned().unwrap_or_default(),
            ),
            Store::Postgres(c) => {
                let rows = c
                    .query(
                        "SELECT data, name FROM characters WHERE token = $1",
                        &[&(token as i64)],
                    )
                    .await
                    .map_err(|e| StoreError(e.to_string()))?;
                match rows.first() {
                    Some(r) => (Some(r.get::<_, Vec<u8>>(0)), r.get::<_, String>(1)),
                    None => (None, String::new()),
                }
            }
        };
        let Some(bytes) = bytes else { return Ok(None) };
        let Some(mut data) = decode_save(&bytes)? else {
            tracing::warn!(
                "save for {token:x} has version {:?} (expected {SAVE_VERSION}): ignored",
                bytes.first()
            );
            return Ok(None);
        };
        data.name = name;
        Ok(Some(data))
    }

    /// Creates an account; the email must be unique (already lower-cased by the caller).
    pub async fn create_account(&self, a: &Account) -> Result<CreateResult, StoreError> {
        match self {
            Store::Memory(m) => {
                let mut g = m.accounts.lock().unwrap();
                if g.contains_key(&a.email) {
                    return Ok(CreateResult::EmailTaken);
                }
                g.insert(a.email.clone(), (a.pw_hash.clone(), a.char_token));
                Ok(CreateResult::Created)
            }
            Store::Postgres(c) => {
                let n = c
                    .execute(
                        "INSERT INTO accounts (email, pw_hash, char_token) VALUES ($1, $2, $3) ON CONFLICT (email) DO NOTHING",
                        &[&a.email, &a.pw_hash, &(a.char_token as i64)],
                    )
                    .await
                    .map_err(|e| StoreError(e.to_string()))?;
                Ok(if n == 1 { CreateResult::Created } else { CreateResult::EmailTaken })
            }
        }
    }

    pub async fn account(&self, email: &str) -> Result<Option<Account>, StoreError> {
        match self {
            Store::Memory(m) => Ok(m.accounts.lock().unwrap().get(email).map(|(h, t)| Account { email: email.into(), pw_hash: h.clone(), char_token: *t })),
            Store::Postgres(c) => {
                let rows = c.query("SELECT pw_hash, char_token FROM accounts WHERE email = $1", &[&email]).await.map_err(|e| StoreError(e.to_string()))?;
                Ok(rows.first().map(|r| Account { email: email.into(), pw_hash: r.get(0), char_token: r.get::<_, i64>(1) as u64 }))
            }
        }
    }

    /// Removes the saved character (the account keeps its token, so the next join starts a fresh character).
    pub async fn delete_character(&self, token: u64) -> Result<(), StoreError> {
        match self {
            Store::Memory(m) => {
                m.chars.lock().unwrap().remove(&token);
                m.names.lock().unwrap().remove(&token);
            }
            Store::Postgres(c) => {
                c.execute("DELETE FROM characters WHERE token = $1", &[&(token as i64)]).await.map_err(|e| StoreError(e.to_string()))?;
            }
        }
        Ok(())
    }

    pub async fn save(&self, token: u64, data: &SaveData) -> Result<(), StoreError> {
        let bytes = bincode::serialize(data).map_err(|e| StoreError(e.to_string()))?;
        match self {
            Store::Memory(m) => {
                m.chars.lock().unwrap().insert(token, bytes);
                m.names.lock().unwrap().insert(token, data.name.clone());
            }
            Store::Postgres(c) => {
                c.execute(
                    "INSERT INTO characters (token, class, level, data, name, updated_at) VALUES ($1, $2, $3, $4, $5, now())
                     ON CONFLICT (token) DO UPDATE SET class = $2, level = $3, data = $4, name = $5, updated_at = now()",
                    &[&(token as i64), &(data.class as i16), &(data.level as i32), &bytes, &data.name],
                )
                .await
                .map_err(|e| StoreError(e.to_string()))?;
            }
        }
        Ok(())
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn sample() -> SaveData {
        SaveData {
            version: SAVE_VERSION,
            class: 3,
            level: 7,
            xp: 1234,
            x: 1.5,
            y: -2.0,
            items: vec![(10_001, 1, 2, 1), (9001, 2, 0, 2)],
            equipment: vec![(10_001, 1, 2), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0)],
            next_uid: 3,
            mastery: vec![0, 40, 0, 90, 0, 0, 0],
            done: vec![1001, 1002],
            flags: vec!["rising_water_done".into()],
            relaxed: true,
            app: [1, 2, 3, 4, 5, 6, 7],
            bags: 2,
            kepeng: 1234,
            skill_uses: vec![0, 10, 0, 40],
            job_tier: 2,
            job_branch: 3,
            road_kills: 7,
            zone: 2,
            grain_day: (20_000, 3),
            spirit: Some(SpiritSave { vessel: 9206, bond: 63, strain: 2, bound: true, counter: 1 }),
            spirit_day: (20_000, 8),
            spirit_week: 2857,
            name: "Seruni".into(),
        }
    }

    #[tokio::test]
    async fn memory_store_round_trips_and_unknown_tokens_are_empty() {
        let s = Store::memory();
        assert_eq!(s.load(5).await.unwrap(), None);
        s.save(5, &sample()).await.unwrap();
        assert_eq!(s.load(5).await.unwrap(), Some(sample()));
        let mut newer = sample();
        newer.level = 8;
        s.save(5, &newer).await.unwrap();
        assert_eq!(
            s.load(5).await.unwrap().unwrap().level,
            8,
            "save overwrites"
        );
        assert_eq!(s.load(6).await.unwrap(), None);
    }

    #[tokio::test]
    async fn accounts_are_unique_by_email() {
        let s = Store::memory();
        let a = Account { email: "a@b.id".into(), pw_hash: "h".into(), char_token: 77 };
        assert_eq!(s.create_account(&a).await.unwrap(), CreateResult::Created);
        assert_eq!(s.create_account(&a).await.unwrap(), CreateResult::EmailTaken);
        assert_eq!(s.account("a@b.id").await.unwrap(), Some(a));
        assert_eq!(s.account("x@y.id").await.unwrap(), None);
    }

    #[tokio::test]
    async fn deleting_a_character_removes_only_that_one() {
        let s = Store::memory();
        s.save(1, &sample()).await.unwrap();
        s.save(2, &sample()).await.unwrap();
        s.delete_character(1).await.unwrap();
        assert_eq!(s.load(1).await.unwrap(), None);
        assert!(s.load(2).await.unwrap().is_some());
        s.delete_character(1).await.unwrap(); // deleting twice is fine
    }

    #[tokio::test]
    async fn other_versions_are_ignored() {
        let s = Store::memory();
        let mut old = sample();
        old.version = 0;
        s.save(1, &old).await.unwrap();
        assert_eq!(s.load(1).await.unwrap(), None);
    }

    /// The pre-uid shapes of the same character, for the old-layout tests.
    fn legacy_items() -> Vec<(u32, u32, u8)> {
        sample().items.iter().map(|&(id, n, grade, _)| (id, n, grade)).collect()
    }
    fn legacy_equipment() -> Vec<(u32, u8)> {
        sample().equipment.iter().map(|&(id, _, grade)| (id, grade)).collect()
    }

    /// Distinct, never-zero uids: the store's guarantee for every layout older than version 11.
    fn distinct_uids(items: &[(u32, u32, u8, u32)]) -> bool {
        let mut uids: Vec<u32> = items.iter().map(|&(.., uid)| uid).collect();
        uids.sort_unstable();
        uids.dedup();
        uids.len() == items.len() && uids.iter().all(|&u| u != 0)
    }

    #[test]
    fn version_nine_saves_load_with_an_empty_spirit_slot_and_their_gear() {
        let SaveData { class, level, xp, x, y, mastery, done, flags, relaxed, app, bags, kepeng, skill_uses, job_tier, job_branch, road_kills, zone, grain_day, .. } = sample();
        let mut items = legacy_items();
        items.push((9206, 1, 0)); // a version-9 character with the Dwadasa Mustika in the bag
        let bytes = bincode::serialize(&SaveV9 {
            version: 9,
            class,
            level,
            xp,
            x,
            y,
            items,
            equipment: legacy_equipment(),
            mastery,
            done,
            flags,
            relaxed,
            app,
            bags,
            kepeng,
            skill_uses,
            job_tier,
            job_branch,
            road_kills,
            zone,
            grain_day,
        })
        .unwrap();
        let d = decode_save(&bytes).unwrap().expect("a version-9 save still loads");
        assert_eq!(d.version, SAVE_VERSION);
        assert_eq!(d.spirit, None, "the spirit slot starts empty");
        assert_eq!(d.spirit_day, (0, 0));
        assert_eq!(d.spirit_week, 0);
        assert_eq!(d.grain_day, (20_000, 3), "the mining tally still survives");
        assert!(d.items.iter().any(|(id, ..)| *id == 9206), "the mustika stays in the bag");
        assert!(distinct_uids(&d.items), "every old bag entry gets its own uid");
        assert_eq!(d.equipment[0], (10_001, 1, 2), "the worn piece names its bag copy");
        assert!(d.next_uid > d.items.iter().map(|&(.., uid)| uid).max().unwrap_or(0));
    }

    #[tokio::test]
    async fn spirit_state_round_trips_through_save() {
        let s = Store::memory();
        s.save(9, &sample()).await.unwrap();
        let d = s.load(9).await.unwrap().unwrap();
        assert_eq!(d.spirit, Some(SpiritSave { vessel: 9206, bond: 63, strain: 2, bound: true, counter: 1 }));
        assert_eq!(d.spirit_day, (20_000, 8));
        assert_eq!(d.spirit_week, 2857);
    }

    #[test]
    fn version_eight_saves_load_with_an_empty_mining_tally() {
        let SaveData { class, level, xp, x, y, mastery, done, flags, relaxed, app, bags, kepeng, skill_uses, job_tier, job_branch, road_kills, zone, .. } = sample();
        let bytes = bincode::serialize(&SaveV8 {
            version: 8,
            class,
            level,
            xp,
            x,
            y,
            items: legacy_items(),
            equipment: legacy_equipment(),
            mastery,
            done,
            flags,
            relaxed,
            app,
            bags,
            kepeng,
            skill_uses,
            job_tier,
            job_branch,
            road_kills,
            zone,
        })
        .unwrap();
        let d = decode_save(&bytes).unwrap().expect("a version-8 save still loads");
        assert_eq!(d.version, SAVE_VERSION);
        assert_eq!(d.grain_day, (0, 0), "the tally starts empty, which only forgives");
        assert_eq!(d.items, sample().items, "grades and gear survive the upgrade");
    }

    #[test]
    fn version_ten_saves_load_with_distinct_uids_and_a_paired_worn_slot() {
        let SaveData { class, level, xp, x, y, mastery, done, flags, relaxed, app, bags, kepeng, skill_uses, job_tier, job_branch, road_kills, zone, grain_day, spirit, spirit_day, spirit_week, .. } = sample();
        let bytes = bincode::serialize(&SaveV10 {
            version: 10,
            class,
            level,
            xp,
            x,
            y,
            items: legacy_items(),
            equipment: legacy_equipment(),
            mastery,
            done,
            flags,
            relaxed,
            app,
            bags,
            kepeng,
            skill_uses,
            job_tier,
            job_branch,
            road_kills,
            zone,
            grain_day,
            spirit,
            spirit_day,
            spirit_week,
        })
        .unwrap();
        let d = decode_save(&bytes).unwrap().expect("a version-10 save still loads");
        assert_eq!(d.version, SAVE_VERSION);
        assert!(distinct_uids(&d.items), "each old bag entry becomes its own instance");
        assert_eq!(d.items[0].3, 1, "uids are assigned in list order");
        assert_eq!(d.equipment[0], (10_001, 1, 2), "the worn definition names its bag copy");
        assert_eq!(d.next_uid, d.items.len() as u32 + 1, "the counter sits above every uid");
        assert_eq!(d.spirit, sample().spirit, "the spirit slot survives the upgrade");
    }

    #[test]
    fn duplicate_definitions_keep_their_own_grade_through_a_save() {
        let mut data = sample();
        // Two swords of one definition: one plain in the bag, one attuned and worn.
        data.items = vec![(10_001, 1, 0, 1), (10_001, 1, 5, 2)];
        data.equipment = vec![(10_001, 2, 5), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0)];
        data.next_uid = 3;
        data.name = String::new(); // the name lives outside the blob (its own column)
        let bytes = bincode::serialize(&data).unwrap();
        let back = decode_save(&bytes).unwrap().unwrap();
        assert_eq!(back, data);
        assert_eq!(back.items[0], (10_001, 1, 0, 1), "the spare stays +0");
        assert_eq!(back.items[1], (10_001, 1, 5, 2), "the worn copy keeps +5 on its own uid");
        assert_eq!(back.equipment[0].1, 2, "the worn slot still names the attuned copy");
    }

    /// Runs only when LEMURIAN_TEST_DATABASE_URL points at a Postgres (docker compose up -d in server/).
    #[tokio::test]
    async fn postgres_round_trip_when_configured() {
        let Ok(url) = std::env::var("LEMURIAN_TEST_DATABASE_URL") else {
            return;
        };
        let s = Store::connect(&url).await.expect("connect");
        let token = 0xDEAD_BEEF_0000_0001u64; // above i64::MAX: checks the bit-cast
        s.save(token, &sample()).await.unwrap();
        assert_eq!(s.load(token).await.unwrap(), Some(sample()));
        assert_eq!(s.load(token ^ 0xFFFF).await.unwrap(), None);
    }
}
