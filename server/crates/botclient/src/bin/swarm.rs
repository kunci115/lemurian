//! Bot swarm benchmark: N headless bots, 20 Hz input, ~10% casting.
//! Usage: LEMURIAN_SERVER=127.0.0.1:7777 swarm <bots> <seconds>
//! Reports packets/s, bytes/s and max packet size received, and how many bots got a Welcome.
use protocol::{decode, encode, ClientMsg, ServerMsg, MAX_PACKET};
use std::sync::atomic::{AtomicU64, Ordering::Relaxed};
use std::sync::Arc;
use std::time::Duration;
use tokio::net::UdpSocket;
use tokio::time::Instant;

#[derive(Default)]
struct Stats {
    welcomed: AtomicU64,
    packets: AtomicU64,
    bytes: AtomicU64,
    max_packet: AtomicU64,
    oversize: AtomicU64,
    hits: AtomicU64,
    oversize_by_tag: [AtomicU64; 32],
}

async fn bot(
    n: u64,
    server: String,
    caster: bool,
    end: Instant,
    stats: Arc<Stats>,
) -> std::io::Result<()> {
    let sock = UdpSocket::bind("127.0.0.1:0").await?;
    sock.connect(&server).await?;
    sock.send(&encode(&ClientMsg::Hello {
        name: format!("bot{n}"),
        class: 1,
        token: 0,
        app: [0; 7],
    }))
    .await?;

    let mut rng = n.wrapping_mul(0x9E37_79B9_7F4A_7C15) | 1; // xorshift, no extra dependency
    let mut dir = (1.0f32, 0.0f32);
    let mut seq = 0u32;
    let mut buf = [0u8; MAX_PACKET + 64];
    let mut tick = tokio::time::interval(Duration::from_millis(50));
    let mut last_cast = Instant::now();
    let mut welcomed = false;
    let mut last_hello = Instant::now();
    while Instant::now() < end {
        tokio::select! {
            _ = tick.tick() => {
                if !welcomed {
                    // Server rate-limits joins per tick and drops the rest silently: retry like a real client.
                    if last_hello.elapsed() > Duration::from_millis(500) {
                        let _ = sock.send(&encode(&ClientMsg::Hello { name: format!("bot{n}"), class: 1, token: 0, app: [0; 7] })).await;
                        last_hello = Instant::now();
                    }
                    continue;
                }
                seq += 1;
                rng ^= rng << 13; rng ^= rng >> 7; rng ^= rng << 17;
                if rng % 40 == 0 { // change heading roughly every 2 s
                    let a = (rng >> 8) as f32 / 1.0e6;
                    dir = (a.cos(), a.sin());
                }
                let _ = sock.send(&encode(&ClientMsg::Input { seq, dir_x: dir.0, dir_y: dir.1 })).await;
                if caster && last_cast.elapsed() > Duration::from_millis(1600) {
                    seq += 1;
                    let _ = sock.send(&encode(&ClientMsg::Cast { seq, skill: 101, target: 1_000_001 })).await;
                    last_cast = Instant::now();
                }
            }
            r = sock.recv(&mut buf) => {
                let Ok(len) = r else { continue };
                stats.packets.fetch_add(1, Relaxed);
                stats.bytes.fetch_add(len as u64, Relaxed);
                stats.max_packet.fetch_max(len as u64, Relaxed);
                if len > MAX_PACKET {
                    stats.oversize.fetch_add(1, Relaxed);
                    // which variant is oversize: the tag is the first little-endian u32
                    let tag = u32::from_le_bytes([buf[0], buf[1], buf[2], buf[3]]) as usize;
                    if tag < 32 {
                        stats.oversize_by_tag[tag].fetch_add(1, Relaxed);
                    }
                }
                match decode::<ServerMsg>(&buf[..len]) {
                    Some(ServerMsg::Welcome { .. }) if !welcomed => { welcomed = true; stats.welcomed.fetch_add(1, Relaxed); }
                    Some(ServerMsg::Hit { .. }) => { stats.hits.fetch_add(1, Relaxed); }
                    _ => {}
                }
            }
        }
    }
    Ok(())
}

#[tokio::main]
async fn main() -> std::io::Result<()> {
    let mut args = std::env::args().skip(1);
    let bots: u64 = args.next().and_then(|s| s.parse().ok()).unwrap_or(100);
    let secs: u64 = args.next().and_then(|s| s.parse().ok()).unwrap_or(30);
    let server = std::env::var("LEMURIAN_SERVER").unwrap_or_else(|_| "127.0.0.1:7777".into());
    let stats = Arc::new(Stats::default());
    let start = Instant::now();
    let end = start + Duration::from_secs(secs);
    println!("swarm: {bots} bots -> {server} for {secs}s (10% casters)");

    let mut tasks = Vec::new();
    for n in 0..bots {
        let (s, st) = (server.clone(), stats.clone());
        tasks.push(tokio::spawn(bot(n, s, n % 10 == 0, end, st)));
        if n % 50 == 49 {
            tokio::time::sleep(Duration::from_millis(20)).await;
        } // ramp up, avoid a join burst
    }

    let mut prev = (0u64, 0u64);
    while Instant::now() < end {
        tokio::time::sleep(Duration::from_secs(5)).await;
        let (p, b) = (stats.packets.load(Relaxed), stats.bytes.load(Relaxed));
        println!(
            "t={:>3}s welcomed={} pkts/s={} KB/s={} max_pkt={}B",
            start.elapsed().as_secs(),
            stats.welcomed.load(Relaxed),
            (p - prev.0) / 5,
            (b - prev.1) / 5 / 1024,
            stats.max_packet.load(Relaxed)
        );
        prev = (p, b);
    }
    for t in tasks {
        let _ = t.await;
    }
    println!(
        "FINAL: bots={bots} welcomed={} packets={} MB={:.1} max_packet={}B oversize={} hits={}",
        stats.welcomed.load(Relaxed),
        stats.packets.load(Relaxed),
        stats.bytes.load(Relaxed) as f64 / 1_048_576.0,
        stats.max_packet.load(Relaxed),
        stats.oversize.load(Relaxed),
        stats.hits.load(Relaxed)
    );
    let by_tag: Vec<String> = stats
        .oversize_by_tag
        .iter()
        .enumerate()
        .filter(|(_, c)| c.load(Relaxed) > 0)
        .map(|(t, c)| format!("tag{t}={}", c.load(Relaxed)))
        .collect();
    println!("oversize_by_tag: {}", by_tag.join(" "));
    Ok(())
}
