//! Authoritative game server: UDP in, bounded queue, single-owner fixed tick (no locks).
mod accounts;
mod llm;
mod quest;
mod speech;
mod world;

use protocol::{decode, encode_into, ClientMsg, ServerMsg, MAX_PACKET, TICK_HZ};
use std::{
    collections::HashMap,
    net::SocketAddr,
    sync::{
        atomic::{AtomicU64, Ordering::Relaxed},
        Arc,
    },
    time::{Duration, Instant},
};
use tokio::{net::UdpSocket, sync::mpsc, time::MissedTickBehavior};
use world::World;

/// Work for the persistence task (the tick loop never waits on the database).
enum StoreReq {
    Load { from: SocketAddr, token: u64, class: u16, name: String, app: [u8; 7] },
    Save(u64, store::SaveData),
}

struct Loaded {
    from: SocketAddr,
    token: u64,
    class: u16,
    name: String,
    app: [u8; 7],
    /// Err: the database failed, so the player must not join as a fresh character (that would overwrite the real one).
    result: Result<Option<store::SaveData>, ()>,
}

const MAX_PENDING_LOADS: usize = 1024;

const MAX_MSGS_PER_TICK: usize = 4096;
const TICK_BUDGET: Duration = Duration::from_millis(40);

/// Split of the per-packet cost, in nanoseconds since the last report (benchmark instrumentation).
static ENCODE_NS: AtomicU64 = AtomicU64::new(0);
static SYS_NS: AtomicU64 = AtomicU64::new(0);

/// Raw `sendto` through the socket's fd. `try_send_to` pays tokio's reactor bookkeeping on every one of the
/// tens of thousands of packets a second the tick loop emits, and at 1000 players that is the tick's whole cost.
/// The socket is non-blocking either way, so a full buffer just drops this tick's snapshot.
#[cfg(unix)]
fn send_to(sock: &UdpSocket, buf: &[u8], to: SocketAddr) {
    use std::os::unix::io::AsRawFd;
    let fd = sock.as_raw_fd();
    // SAFETY: `sa` is zero-initialised and only the fields the kernel reads are written; the length passed is the
    // size of the struct itself.
    unsafe {
        match to {
            SocketAddr::V4(a) => {
                let mut sa: libc::sockaddr_in = std::mem::zeroed();
                sa.sin_family = libc::AF_INET as libc::sa_family_t;
                sa.sin_port = a.port().to_be();
                sa.sin_addr = libc::in_addr {
                    s_addr: u32::from_ne_bytes(a.ip().octets()),
                };
                #[cfg(target_os = "macos")]
                {
                    sa.sin_len = std::mem::size_of::<libc::sockaddr_in>() as u8;
                }
                libc::sendto(
                    fd,
                    buf.as_ptr().cast(),
                    buf.len(),
                    0,
                    (&sa as *const libc::sockaddr_in).cast(),
                    std::mem::size_of::<libc::sockaddr_in>() as libc::socklen_t,
                );
            }
            SocketAddr::V6(a) => {
                let mut sa: libc::sockaddr_in6 = std::mem::zeroed();
                sa.sin6_family = libc::AF_INET6 as libc::sa_family_t;
                sa.sin6_port = a.port().to_be();
                sa.sin6_addr = libc::in6_addr {
                    s6_addr: a.ip().octets(),
                };
                sa.sin6_flowinfo = a.flowinfo();
                sa.sin6_scope_id = a.scope_id();
                #[cfg(target_os = "macos")]
                {
                    sa.sin6_len = std::mem::size_of::<libc::sockaddr_in6>() as u8;
                }
                libc::sendto(
                    fd,
                    buf.as_ptr().cast(),
                    buf.len(),
                    0,
                    (&sa as *const libc::sockaddr_in6).cast(),
                    std::mem::size_of::<libc::sockaddr_in6>() as libc::socklen_t,
                );
            }
        }
    }
}

#[cfg(not(unix))]
fn send_to(sock: &UdpSocket, buf: &[u8], to: SocketAddr) {
    let _ = sock.try_send_to(buf, to);
}

fn encode_timed(msg: &ServerMsg, buf: &mut Vec<u8>) {
    let t = Instant::now();
    encode_into(msg, buf);
    debug_assert!(
        buf.len() <= MAX_PACKET,
        "packet {} > {MAX_PACKET}",
        buf.len()
    );
    ENCODE_NS.fetch_add(t.elapsed().as_nanos() as u64, Relaxed);
}

fn send(sock: &UdpSocket, buf: &mut Vec<u8>, to: SocketAddr, msg: &ServerMsg) {
    encode_timed(msg, buf);
    let t = Instant::now();
    send_to(sock, buf, to); // non-blocking; a full socket buffer drops (UDP semantics)
    SYS_NS.fetch_add(t.elapsed().as_nanos() as u64, Relaxed);
}

/// The snapshot stream: one packet per player per tick, which at 1000 players is more `sendto` time than the tick
/// itself has. The tick encodes each snapshot and hands it to a small pool of sender threads (a player always goes
/// to the same worker, and the client ignores a snapshot older than the last one it applied, so UDP reordering
/// stays harmless). Buffers are recycled through a free list, so the steady state allocates nothing.
struct Dispatcher {
    workers: Vec<std::sync::mpsc::Sender<(SocketAddr, Vec<u8>)>>,
    free: std::sync::mpsc::Receiver<Vec<u8>>,
    next: usize,
}

impl Dispatcher {
    fn new(sock: Arc<UdpSocket>) -> Self {
        let lanes = std::thread::available_parallelism()
            .map(|n| n.get().clamp(2, 4))
            .unwrap_or(2);
        let (free_tx, free) = std::sync::mpsc::channel();
        let mut workers = Vec::with_capacity(lanes);
        for _ in 0..lanes {
            let (tx, rx) = std::sync::mpsc::channel::<(SocketAddr, Vec<u8>)>();
            let sock = sock.clone();
            let free_tx = free_tx.clone();
            std::thread::spawn(move || {
                while let Ok((to, mut buf)) = rx.recv() {
                    let t = Instant::now();
                    send_to(&sock, &buf, to);
                    SYS_NS.fetch_add(t.elapsed().as_nanos() as u64, Relaxed);
                    buf.clear();
                    if free_tx.send(buf).is_err() {
                        break;
                    }
                }
            });
            workers.push(tx);
        }
        Dispatcher { workers, free, next: 0 }
    }

    fn buffer(&self) -> Vec<u8> {
        self.free
            .try_recv()
            .unwrap_or_else(|_| Vec::with_capacity(MAX_PACKET))
    }

    fn send(&mut self, to: SocketAddr, buf: Vec<u8>) {
        let lane = self.next % self.workers.len();
        self.next += 1;
        let _ = self.workers[lane].send((to, buf)); // a lost worker drops its packet, like a full send buffer
    }
}

#[tokio::main]
async fn main() -> std::io::Result<()> {
    tracing_subscriber::fmt::init();
    let addr = std::env::var("LEMURIAN_BIND").unwrap_or_else(|_| "127.0.0.1:7777".into());
    let sock = Arc::new(UdpSocket::bind(&addr).await?);
    tracing::info!("gameserver listening on {addr}");
    let mut dispatcher = Dispatcher::new(sock.clone());

    // Receive task: decode and enqueue. Bounded; when full we DROP (backpressure), never block.
    let (tx, mut rx) = mpsc::channel::<(SocketAddr, ClientMsg)>(8192);
    {
        let sock = sock.clone();
        tokio::spawn(async move {
            let mut buf = [0u8; MAX_PACKET + 1];
            loop {
                let Ok((n, from)) = sock.recv_from(&mut buf).await else {
                    continue;
                };
                if let Some(msg) = decode::<ClientMsg>(&buf[..n]) {
                    let _ = tx.try_send((from, msg));
                }
            }
        });
    }

    // Optional persistence: DATABASE_URL=postgres://... (see server/docker-compose.yml). Without it characters live in memory only.
    let mut persistence: Option<(mpsc::UnboundedSender<StoreReq>, mpsc::UnboundedReceiver<Loaded>)> = None;
    let mut account_store: Option<Arc<store::Store>> = None;
    if let Ok(url) = std::env::var("DATABASE_URL") {
        match store::Store::connect(&url).await {
            Ok(st) => {
                let st = Arc::new(st);
                account_store = Some(st.clone());
                let (req_tx, mut req_rx) = mpsc::unbounded_channel::<StoreReq>();
                let (done_tx, done_rx) = mpsc::unbounded_channel::<Loaded>();
                tokio::spawn(async move {
                    while let Some(req) = req_rx.recv().await {
                        match req {
                            StoreReq::Load { from, token, class, name, app } => {
                                let result = st.load(token).await.map_err(|e| tracing::error!("load {token:x} failed: {e}"));
                                let _ = done_tx.send(Loaded { from, token, class, name, app, result });
                            }
                            StoreReq::Save(token, data) => {
                                if let Err(e) = st.save(token, &data).await {
                                    tracing::error!("save {token:x} failed: {e}");
                                }
                            }
                        }
                    }
                });
                tracing::info!("persistence on (postgres)");
                persistence = Some((req_tx, done_rx));
            }
            Err(e) => tracing::error!("DATABASE_URL set but the database is unreachable ({e}): running without persistence"),
        }
    }
    // Accounts: register/login over HTTP. Without a database they live in memory only (lost on restart).
    let account_store = account_store.unwrap_or_else(|| {
        tracing::warn!("no database: accounts are kept in memory only");
        Arc::new(store::Store::memory())
    });
    let http = std::env::var("LEMURIAN_HTTP").unwrap_or_else(|_| "127.0.0.1:7778".into());
    tokio::spawn(accounts::serve(Box::leak(http.into_boxed_str()), account_store));
    let mut pending: std::collections::HashSet<SocketAddr> = std::collections::HashSet::new();

    // Tick task owns every zone exclusively: no mutex, no contention. One World per zone; a player is
    // routed to the zone of their race on Hello and stays there.
    let mut worlds: Vec<World> = content::zone::ZONES.iter().map(World::new).collect();
    let mut route: HashMap<SocketAddr, usize> = HashMap::new();
    // NPC speech provider: None unless LEMURIAN_LLM_URL and LEMURIAN_LLM_MODEL are set (see llm.rs).
    let mut llm_answers = llm::start();
    let mut out = Vec::with_capacity(MAX_PACKET);
    let mut interval = tokio::time::interval(Duration::from_millis(1000 / TICK_HZ));
    interval.set_missed_tick_behavior(MissedTickBehavior::Skip); // never let ticks stack up
                                                                 // Tick-time stats, logged every 5 s, for the bot-swarm benchmark (docs/architecture-scaling.md).
    let mut samples: Vec<Duration> = Vec::with_capacity(TICK_HZ as usize * 5);
    let mut last_report = Instant::now();
    // Where the tick's time goes, averaged over the same 5 s window.
    let mut acc = (Duration::ZERO, Duration::ZERO, Duration::ZERO);
    let mut build = Duration::ZERO;
    let shutdown = tokio::signal::ctrl_c();
    tokio::pin!(shutdown);
    loop {
        tokio::select! {
            _ = interval.tick() => {}
            _ = &mut shutdown => {
                tracing::info!("shutting down: saving characters");
                if let Some((req_tx, _)) = &persistence {
                    for world in &mut worlds {
                        for (token, data) in world.save_all() {
                            let _ = req_tx.send(StoreReq::Save(token, data));
                        }
                    }
                }
                // give the persistence task a moment to flush, then leave
                tokio::time::sleep(Duration::from_millis(800)).await;
                break;
            }
        }
        let t0 = Instant::now();
        for _ in 0..MAX_MSGS_PER_TICK {
            let Ok((from, msg)) = rx.try_recv() else {
                break;
            };
            // Known sender: its zone. Unknown sender: only a valid Hello may pick a zone, and the route is
            // remembered only once the world accepted the player (a Hello flood cannot grow the table).
            let zi = match route.get(&from) {
                Some(&z) => z,
                None => match &msg {
                    ClientMsg::Hello { name, class, token, app } if *token != 0 => {
                        // A reconnecting character goes back to the zone that still holds its body, even when a
                        // portal has moved it away from the zone of its race.
                        if let Some(z) = worlds.iter().position(|w| w.has_token(*token)) {
                            z
                        } else if persistence.is_some() {
                            // Load the saved character in the background; the join happens when the result arrives.
                            if content::class(*class).is_some() && pending.len() < MAX_PENDING_LOADS && pending.insert(from) {
                                if let Some((req_tx, _)) = &persistence {
                                    let _ = req_tx.send(StoreReq::Load { from, token: *token, class: *class, name: name.clone(), app: *app });
                                }
                            }
                            continue;
                        } else {
                            // no database: the class decides the zone, as for a fresh guest
                            match content::class(*class) {
                                Some(c) => content::zone::zone_index_for_race(c.race),
                                None => continue,
                            }
                        }
                    }
                    ClientMsg::Hello { class, .. } => match content::class(*class) {
                        Some(c) => content::zone::zone_index_for_race(c.race),
                        None => continue,
                    },
                    _ => continue,
                },
            };
            let reply = worlds[zi].handle(from, msg);
            if let Some(reply) = reply {
                if matches!(reply, ServerMsg::Welcome { .. }) {
                    route.insert(from, zi);
                }
                send(&sock, &mut out, from, &reply);
            }
        }
        // Finished loads: join the player with the saved state (or as a new character when none exists).
        if let Some((_, done_rx)) = persistence.as_mut() {
            while let Ok(done) = done_rx.try_recv() {
                pending.remove(&done.from);
                let Ok(save) = done.result else { continue };
                let class = save.as_ref().map(|d| d.class).unwrap_or(done.class);
                let Some(c) = content::class(class) else { continue };
                // a saved character resumes in the zone it left (when that zone is of its own people), else at the hub
                let zi = save
                    .as_ref()
                    .and_then(|d| content::zone::zone_index(d.zone))
                    .filter(|&z| content::zone::ZONES[z].race == c.race)
                    .unwrap_or_else(|| content::zone::zone_index_for_race(c.race));
                if let Some(reply) = worlds[zi].join(done.from, class, &done.name, done.token, save.as_ref(), done.app) {
                    if matches!(reply, ServerMsg::Welcome { .. }) {
                        route.insert(done.from, zi);
                    }
                    send(&sock, &mut out, done.from, &reply);
                }
            }
        }
        // Portals: move characters that stepped into a gate from one world to another, then tell their client.
        for wi in 0..worlds.len() {
            for (addr, to, x, y) in worlds[wi].take_transfers() {
                let Some(ti) = content::zone::zone_index(to) else { continue };
                let Some(player) = worlds[wi].detach(addr) else { continue };
                match worlds[ti].attach(player, x, y) {
                    Ok(welcome) => {
                        route.insert(addr, ti);
                        send(&sock, &mut out, addr, &welcome);
                    }
                    Err(back) => {
                        // the target is full: the character goes back where it was, a few metres from the gate
                        if let Ok(welcome) = worlds[wi].attach(back, 0.0, 0.0) {
                            send(&sock, &mut out, addr, &welcome);
                        }
                    }
                }
            }
        }
        // Model answers that finished since the last tick. The player may have gone, so deliver_speech checks.
        if let Some(rx) = llm_answers.as_mut() {
            while let Ok(a) = rx.try_recv() {
                if let Some(&zi) = route.get(&a.addr) {
                    worlds[zi].deliver_speech(a.addr, a.npc, a.speaker, &a.reply);
                }
            }
        }
        let mut players = 0;
        for world in &mut worlds {
            let t = Instant::now();
            world.tick();
            acc.0 += t.elapsed();
            let t = Instant::now();
            for (to, msg) in world.take_outbox() {
                send(&sock, &mut out, to, &msg);
            }
            acc.1 += t.elapsed();
            let t = Instant::now();
            world.for_each_snapshot(|to, msg| {
                let mut buf = dispatcher.buffer();
                encode_timed(msg, &mut buf);
                dispatcher.send(to, buf);
            });
            acc.2 += t.elapsed();
            build += std::mem::take(&mut world.snap_build);
            for gone in world.take_evicted() {
                route.remove(&gone);
            }
            for (token, data) in world.take_saves() {
                if let Some((req_tx, _)) = &persistence {
                    let _ = req_tx.send(StoreReq::Save(token, data));
                }
            }
            players += world.player_count();
        }
        let spent = t0.elapsed();
        samples.push(spent);
        if last_report.elapsed() >= Duration::from_secs(5) {
            samples.sort_unstable();
            let pct = |p: usize| samples[(samples.len() * p / 100).min(samples.len() - 1)];
            if players > 0 {
                let n = samples.len().max(1) as u32;
                tracing::info!(
                    "tick stats: players={} ticks={} p50={:?} p99={:?} max={:?} (tick {:?}, outbox {:?}, snapshots {:?})",
                    players,
                    samples.len(),
                    pct(50),
                    pct(99),
                    samples[samples.len() - 1],
                    acc.0 / n,
                    acc.1 / n,
                    acc.2 / n
                );
                let ms = |ns: u64| Duration::from_nanos(ns) / n;
                tracing::info!(
                    "  snapshots: build {:?}, encode {:?}, udp {:?} (all senders) per tick",
                    build / n,
                    ms(ENCODE_NS.swap(0, Relaxed)),
                    ms(SYS_NS.swap(0, Relaxed))
                );
            }
            samples.clear();
            acc = (Duration::ZERO, Duration::ZERO, Duration::ZERO);
            build = Duration::ZERO;
            last_report = Instant::now();
        }
        if spent > TICK_BUDGET {
            tracing::warn!("tick over budget: {spent:?} with {players} players");
        }
    }
    Ok(())
}
