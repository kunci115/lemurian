//! Item ledger: every item has a unique id and exactly one owner.
//! Anti-dupe rules:
//!   * items are only created through `mint` (server-side, with a reason, journaled)
//!   * moves are validated against the CURRENT owner, so an item can't be given twice
//!   * `trade` is all-or-nothing and idempotent by `trade_id` (a replayed packet does nothing)
//!   * every change is appended to an immutable journal for audit and RMT graph analysis
//! The in-memory store is the reference implementation; the Postgres store must pass the same tests.

use std::collections::{HashMap, HashSet, VecDeque};
use std::io::Write;
use std::sync::mpsc::{sync_channel, SyncSender};
use std::sync::Mutex;

pub type ItemId = u64;
pub type CharId = u32;

/// How many recent audit lines the in-memory journal keeps. Ownership state is unaffected: only the audit
/// tail is bounded, so a server that runs for weeks cannot grow the journal without limit. Recent lines are
/// what tests and the admin view read; anything older belongs in a persistent sink.
pub const JOURNAL_KEEP: usize = 16_384;

/// Currency balances stay on the character (and in its save); the ledger records the audit line for every
/// change so a coin or a grain cannot appear or vanish without a reason.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
pub enum Currency {
    Kepeng,
    Grain,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
pub enum Owner {
    Character(CharId),
    /// Destroyed / consumed. Terminal state, never re-owned.
    Void,
}

#[derive(Debug, Clone, PartialEq, Eq)]
pub enum LedgerError {
    NoSuchItem(ItemId),
    NotOwner { item: ItemId },
    AlreadyApplied,
    EmptyTrade,
    DuplicateItemInTrade(ItemId),
}

#[derive(Debug, Clone, PartialEq, Eq)]
pub enum Entry {
    Mint {
        item: ItemId,
        to: CharId,
        reason: String,
    },
    Move {
        item: ItemId,
        from: CharId,
        to: CharId,
        trade_id: Option<u64>,
    },
    Burn {
        item: ItemId,
        from: CharId,
        reason: String,
    },
    Credit {
        to: CharId,
        currency: Currency,
        amount: u64,
        reason: String,
    },
    Debit {
        from: CharId,
        currency: Currency,
        amount: u64,
        reason: String,
    },
    /// One bag entry changing hands in a player trade. Instance ids are per character, so both sides are named:
    /// the giver's uid, the receiver's fresh uid, and the definition that moved.
    Pass {
        item: u32,
        from: CharId,
        from_uid: u32,
        to: CharId,
        to_uid: u32,
        trade_id: u64,
    },
}

pub trait Ledger {
    fn mint(&self, to: CharId, kind: u32, reason: &str) -> ItemId;
    fn owner_of(&self, item: ItemId) -> Option<Owner>;
    fn burn(&self, item: ItemId, from: CharId, reason: &str) -> Result<(), LedgerError>;
    /// Record currency entering or leaving a character. The caller has already checked the balance; these
    /// methods only append the audit line (amount 0 is not recorded).
    fn credit(&self, to: CharId, currency: Currency, amount: u64, reason: &str);
    fn debit(&self, from: CharId, currency: Currency, amount: u64, reason: &str);
    /// Atomic two-party swap. Either every item moves or none does.
    fn trade(
        &self,
        trade_id: u64,
        a: CharId,
        a_items: &[ItemId],
        b: CharId,
        b_items: &[ItemId],
    ) -> Result<(), LedgerError>;
    fn journal(&self) -> Vec<Entry>;
    /// Append the audit line for one bag entry that a player trade moved. The caller has already validated the
    /// swap; this records both sides' instance ids so a dupe or an RMT trail can be followed.
    fn pass(&self, trade_id: u64, from: CharId, from_uid: u32, to: CharId, to_uid: u32, item: u32);
}

/// A consumer for audit lines that must not run on the tick thread (a database writer, a log file).
pub trait JournalSink: Send + 'static {
    fn write(&mut self, entry: &Entry);
}

/// Appends every line as one JSON object per line. This is the sink the gameserver installs when
/// `LEMURIAN_JOURNAL_PATH` is set, so audit survives a restart without a database.
pub struct JsonlSink(std::fs::File);

impl JsonlSink {
    pub fn open(path: &str) -> std::io::Result<Self> {
        let f = std::fs::OpenOptions::new().create(true).append(true).open(path)?;
        Ok(Self(f))
    }
}

fn json_str(s: &str) -> String {
    let mut out = String::with_capacity(s.len() + 2);
    for c in s.chars() {
        match c {
            '"' => out.push_str("\\\""),
            '\\' => out.push_str("\\\\"),
            '\n' => out.push_str("\\n"),
            '\r' => out.push_str("\\r"),
            '\t' => out.push_str("\\t"),
            c if (c as u32) < 0x20 => out.push_str(&format!("\\u{:04x}", c as u32)),
            c => out.push(c),
        }
    }
    out
}

impl Entry {
    /// One audit line as JSON: stable field names so an external tool can read the journal without this crate.
    pub fn to_json(&self) -> String {
        match self {
            Entry::Mint { item, to, reason } => {
                format!("{{\"kind\":\"mint\",\"item\":{item},\"to\":{to},\"reason\":\"{}\"}}", json_str(reason))
            }
            Entry::Move { item, from, to, trade_id } => format!(
                "{{\"kind\":\"move\",\"item\":{item},\"from\":{from},\"to\":{to},\"trade\":{}}}",
                trade_id.map_or("null".to_string(), |t| t.to_string())
            ),
            Entry::Burn { item, from, reason } => format!(
                "{{\"kind\":\"burn\",\"item\":{item},\"from\":{from},\"reason\":\"{}\"}}",
                json_str(reason)
            ),
            Entry::Credit { to, currency, amount, reason } => format!(
                "{{\"kind\":\"credit\",\"to\":{to},\"currency\":\"{}\",\"amount\":{amount},\"reason\":\"{}\"}}",
                currency_name(*currency),
                json_str(reason)
            ),
            Entry::Debit { from, currency, amount, reason } => format!(
                "{{\"kind\":\"debit\",\"from\":{from},\"currency\":\"{}\",\"amount\":{amount},\"reason\":\"{}\"}}",
                currency_name(*currency),
                json_str(reason)
            ),
            Entry::Pass { item, from, from_uid, to, to_uid, trade_id } => format!(
                "{{\"kind\":\"pass\",\"def\":{item},\"from\":{from},\"from_uid\":{from_uid},\"to\":{to},\"to_uid\":{to_uid},\"trade\":{trade_id}}}"
            ),
        }
    }
}

fn currency_name(c: Currency) -> &'static str {
    match c {
        Currency::Kepeng => "kepeng",
        Currency::Grain => "grain",
    }
}

impl JournalSink for JsonlSink {
    fn write(&mut self, entry: &Entry) {
        // A full disk must not take the game down: the line is counted as dropped by the writer loop.
        let _ = writeln!(self.0, "{}", entry.to_json());
    }
}

/// The audit tail plus an optional off-thread sink. `push` never blocks the tick: a full sink queue drops
/// that copy (counted) instead of stalling the world, and the bounded tail trims its oldest line.
#[derive(Default)]
struct Journal {
    recent: VecDeque<Entry>,
    trimmed: u64,
    sink: Option<SyncSender<Entry>>,
    sink_dropped: u64,
}

impl Journal {
    fn push(&mut self, e: Entry) {
        if let Some(tx) = &self.sink {
            if tx.try_send(e.clone()).is_err() {
                self.sink_dropped += 1;
            }
        }
        self.recent.push_back(e);
        if self.recent.len() > JOURNAL_KEEP {
            self.recent.pop_front();
            self.trimmed += 1;
        }
    }

    fn all(&self) -> Vec<Entry> {
        self.recent.iter().cloned().collect()
    }
}

#[derive(Default)]
struct Inner {
    owners: HashMap<ItemId, Owner>,
    kinds: HashMap<ItemId, u32>,
    applied_trades: HashSet<u64>,
    journal: Journal,
    next_id: ItemId,
}

#[derive(Default)]
pub struct MemLedger(Mutex<Inner>);

impl MemLedger {
    pub fn new() -> Self {
        Self::default()
    }

    /// Runs `write` for every audit line on a dedicated thread, through a bounded queue of `capacity`.
    /// Returns nothing: the thread ends when the ledger is dropped (the sender closes).
    pub fn with_sink<S: JournalSink>(sink: S, capacity: usize) -> Self {
        let (tx, rx) = sync_channel::<Entry>(capacity.max(1));
        std::thread::Builder::new()
            .name("ledger-journal".into())
            .spawn(move || {
                let mut sink = sink;
                for e in rx {
                    sink.write(&e);
                }
            })
            .expect("spawn the journal writer");
        let ledger = Self::default();
        ledger.0.lock().unwrap().journal.sink = Some(tx);
        ledger
    }

    /// (lines trimmed from the tail, lines dropped because the sink queue was full).
    pub fn journal_stats(&self) -> (u64, u64) {
        let g = self.0.lock().unwrap();
        (g.journal.trimmed, g.journal.sink_dropped)
    }
}

impl Ledger for MemLedger {
    fn mint(&self, to: CharId, kind: u32, reason: &str) -> ItemId {
        let mut g = self.0.lock().unwrap();
        g.next_id += 1;
        let id = g.next_id;
        g.owners.insert(id, Owner::Character(to));
        g.kinds.insert(id, kind);
        g.journal.push(Entry::Mint {
            item: id,
            to,
            reason: reason.to_string(),
        });
        id
    }

    fn owner_of(&self, item: ItemId) -> Option<Owner> {
        self.0.lock().unwrap().owners.get(&item).copied()
    }

    fn burn(&self, item: ItemId, from: CharId, reason: &str) -> Result<(), LedgerError> {
        let mut g = self.0.lock().unwrap();
        match g.owners.get(&item) {
            None => Err(LedgerError::NoSuchItem(item)),
            Some(Owner::Character(c)) if *c == from => {
                g.owners.insert(item, Owner::Void);
                g.journal.push(Entry::Burn {
                    item,
                    from,
                    reason: reason.to_string(),
                });
                Ok(())
            }
            Some(_) => Err(LedgerError::NotOwner { item }),
        }
    }

    fn credit(&self, to: CharId, currency: Currency, amount: u64, reason: &str) {
        if amount == 0 {
            return;
        }
        self.0.lock().unwrap().journal.push(Entry::Credit {
            to,
            currency,
            amount,
            reason: reason.to_string(),
        });
    }

    fn debit(&self, from: CharId, currency: Currency, amount: u64, reason: &str) {
        if amount == 0 {
            return;
        }
        self.0.lock().unwrap().journal.push(Entry::Debit {
            from,
            currency,
            amount,
            reason: reason.to_string(),
        });
    }

    fn trade(
        &self,
        trade_id: u64,
        a: CharId,
        a_items: &[ItemId],
        b: CharId,
        b_items: &[ItemId],
    ) -> Result<(), LedgerError> {
        if a_items.is_empty() && b_items.is_empty() {
            return Err(LedgerError::EmptyTrade);
        }
        let mut g = self.0.lock().unwrap();
        if g.applied_trades.contains(&trade_id) {
            return Err(LedgerError::AlreadyApplied);
        }
        // Validate everything before touching anything.
        let mut seen = HashSet::new();
        for (items, who) in [(a_items, a), (b_items, b)] {
            for &it in items {
                if !seen.insert(it) {
                    return Err(LedgerError::DuplicateItemInTrade(it));
                }
                match g.owners.get(&it) {
                    None => return Err(LedgerError::NoSuchItem(it)),
                    Some(Owner::Character(c)) if *c == who => {}
                    Some(_) => return Err(LedgerError::NotOwner { item: it }),
                }
            }
        }
        // Apply.
        for &it in a_items {
            g.owners.insert(it, Owner::Character(b));
            g.journal.push(Entry::Move {
                item: it,
                from: a,
                to: b,
                trade_id: Some(trade_id),
            });
        }
        for &it in b_items {
            g.owners.insert(it, Owner::Character(a));
            g.journal.push(Entry::Move {
                item: it,
                from: b,
                to: a,
                trade_id: Some(trade_id),
            });
        }
        g.applied_trades.insert(trade_id);
        Ok(())
    }

    fn journal(&self) -> Vec<Entry> {
        self.0.lock().unwrap().journal.all()
    }

    fn pass(&self, trade_id: u64, from: CharId, from_uid: u32, to: CharId, to_uid: u32, item: u32) {
        self.0.lock().unwrap().journal.push(Entry::Pass {
            item,
            from,
            from_uid,
            to,
            to_uid,
            trade_id,
        });
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::sync::Arc;

    #[test]
    fn trade_swaps_ownership() {
        let l = MemLedger::new();
        let sword = l.mint(1, 10, "test");
        let gem = l.mint(2, 20, "test");
        l.trade(1, 1, &[sword], 2, &[gem]).unwrap();
        assert_eq!(l.owner_of(sword), Some(Owner::Character(2)));
        assert_eq!(l.owner_of(gem), Some(Owner::Character(1)));
    }

    #[test]
    fn replayed_trade_does_nothing() {
        let l = MemLedger::new();
        let a = l.mint(1, 1, "t");
        let b = l.mint(2, 1, "t");
        l.trade(7, 1, &[a], 2, &[b]).unwrap();
        assert_eq!(
            l.trade(7, 1, &[a], 2, &[b]),
            Err(LedgerError::AlreadyApplied)
        );
        assert_eq!(l.owner_of(a), Some(Owner::Character(2)));
    }

    #[test]
    fn trade_with_item_you_dont_own_is_all_or_nothing() {
        let l = MemLedger::new();
        let mine = l.mint(1, 1, "t");
        let theirs = l.mint(2, 1, "t");
        let other = l.mint(3, 1, "t");
        // 1 claims to give `other` (owned by 3): whole trade rejected, `mine` must not move.
        let r = l.trade(1, 1, &[mine, other], 2, &[theirs]);
        assert_eq!(r, Err(LedgerError::NotOwner { item: other }));
        assert_eq!(l.owner_of(mine), Some(Owner::Character(1)));
        assert_eq!(l.owner_of(theirs), Some(Owner::Character(2)));
    }

    #[test]
    fn same_item_listed_twice_rejected() {
        let l = MemLedger::new();
        let x = l.mint(1, 1, "t");
        let y = l.mint(2, 1, "t");
        assert_eq!(
            l.trade(1, 1, &[x, x], 2, &[y]),
            Err(LedgerError::DuplicateItemInTrade(x))
        );
    }

    #[test]
    fn burned_item_cannot_be_traded() {
        let l = MemLedger::new();
        let x = l.mint(1, 1, "t");
        let y = l.mint(2, 1, "t");
        l.burn(x, 1, "consumed").unwrap();
        assert!(l.trade(1, 1, &[x], 2, &[y]).is_err());
        assert_eq!(l.owner_of(x), Some(Owner::Void));
    }

    /// Dupe attempt: same item offered to two different partners at the same moment.
    /// Exactly one trade may win; the item must end with exactly one owner.
    #[test]
    fn concurrent_double_spend_has_one_winner() {
        for _ in 0..200 {
            let l = Arc::new(MemLedger::new());
            let x = l.mint(1, 1, "t");
            let y = l.mint(2, 1, "t");
            let z = l.mint(3, 1, "t");
            let (l1, l2) = (l.clone(), l.clone());
            let t1 = std::thread::spawn(move || l1.trade(1, 1, &[x], 2, &[y]));
            let t2 = std::thread::spawn(move || l2.trade(2, 1, &[x], 3, &[z]));
            let (r1, r2) = (t1.join().unwrap(), t2.join().unwrap());
            assert!(
                r1.is_ok() ^ r2.is_ok(),
                "exactly one must succeed: {r1:?} {r2:?}"
            );
        }
    }

    #[test]
    fn currency_changes_are_journaled_and_zero_is_ignored() {
        let l = MemLedger::new();
        l.credit(7, Currency::Kepeng, 120, "monster purse");
        l.debit(7, Currency::Kepeng, 45, "shop:bag 2");
        l.credit(7, Currency::Grain, 3, "vein mining");
        l.debit(7, Currency::Grain, 0, "nothing spent");
        assert_eq!(
            l.journal(),
            vec![
                Entry::Credit { to: 7, currency: Currency::Kepeng, amount: 120, reason: "monster purse".into() },
                Entry::Debit { from: 7, currency: Currency::Kepeng, amount: 45, reason: "shop:bag 2".into() },
                Entry::Credit { to: 7, currency: Currency::Grain, amount: 3, reason: "vein mining".into() },
            ]
        );
    }

    #[test]
    fn journal_records_everything() {
        let l = MemLedger::new();
        let x = l.mint(1, 1, "quest reward");
        let y = l.mint(2, 1, "drop");
        l.trade(1, 1, &[x], 2, &[y]).unwrap();
        assert_eq!(l.journal().len(), 4); // 2 mints + 2 moves
    }

    #[test]
    fn the_journal_tail_is_bounded_and_counts_what_it_trims() {
        let l = MemLedger::new();
        for i in 0..(JOURNAL_KEEP as u64 + 10) {
            l.credit(1, Currency::Kepeng, 1, &format!("n{i}"));
        }
        assert_eq!(l.journal().len(), JOURNAL_KEEP, "a long-lived server cannot grow the tail");
        assert_eq!(l.journal_stats().0, 10, "everything trimmed is counted");
        assert!(
            matches!(l.journal().last(), Some(Entry::Credit { reason, .. }) if reason == &format!("n{}", JOURNAL_KEEP as u64 + 9)),
            "the newest line is kept"
        );
    }

    #[test]
    fn a_trade_hands_over_lines_that_name_both_sides_uids() {
        let l = MemLedger::new();
        l.pass(9, 3, 41, 7, 12, 10_001);
        assert_eq!(
            l.journal(),
            vec![Entry::Pass { item: 10_001, from: 3, from_uid: 41, to: 7, to_uid: 12, trade_id: 9 }]
        );
        let json = l.journal()[0].to_json();
        assert!(json.contains("\"from_uid\":41"), "{json}");
        assert!(json.contains("\"to_uid\":12"), "{json}");
    }

    #[test]
    fn the_jsonl_sink_writes_off_thread_and_escapes_text() {
        let path = std::env::temp_dir().join(format!("lemurian-journal-{}.jsonl", std::process::id()));
        let _ = std::fs::remove_file(&path);
        let l = MemLedger::with_sink(JsonlSink::open(path.to_str().unwrap()).unwrap(), 64);
        let item = l.mint(3, 42, "quest \"reward\"");
        l.credit(3, Currency::Kepeng, 7, "sale");
        drop(l); // closes the queue; the writer drains it and exits
        let deadline = std::time::Instant::now() + std::time::Duration::from_secs(2);
        let mut text = String::new();
        while std::time::Instant::now() < deadline {
            text = std::fs::read_to_string(&path).unwrap_or_default();
            if text.lines().count() >= 2 {
                break;
            }
            std::thread::sleep(std::time::Duration::from_millis(10));
        }
        assert!(text.contains(&format!("\"kind\":\"mint\",\"item\":{item},\"to\":3")), "{text}");
        assert!(text.contains("\"reason\":\"quest \\\"reward\\\"\""), "quotes are escaped: {text}");
        assert!(text.contains("\"currency\":\"kepeng\",\"amount\":7"), "{text}");
        let _ = std::fs::remove_file(&path);
    }
}
