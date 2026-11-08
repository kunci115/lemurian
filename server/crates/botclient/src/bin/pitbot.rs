//! Pit load test: N headless bots walk to a world boss, pile onto it, and report what the fight did.
//!
//! Usage: `pitbot <bots> <seconds> [kind]`
//!   `LEMURIAN_SERVER`    server address (default 127.0.0.1:7777)
//!   `LEMURIAN_PIT_KIND`  boss kind (default 8 = Dwadasa; 14 = Slag Colossus)
//!   `LEMURIAN_PIT_CLASS` character class (default 1, or 4 for the Colossus's people)
//!
//! Each bot is its own UDP socket, as a real client is. The server admits 50 joins per tick and silently drops
//! the rest, so a bot retries its Hello until it gets a Welcome, which ramps the crowd exactly as the guard does.
//! The report is printed once at the end; exit code 1 means a hard invariant broke (the boss's max HP shrank
//! without a reset, the spawn died more than once, or a crowd of 40+ could not kill it at all).
use botclient::plan;
use content::Race;
use protocol::{decode, encode, ClientMsg, MobState, PlayerState, ServerMsg, MAX_PACKET};
use std::collections::HashSet;
use std::time::Duration;
use tokio::net::UdpSocket;
use tokio::time::Instant;

/// Skill 201/101/301 all reach past the stones: the nearest Kemuning stone stands 20 m from Dwadasa's
/// spawn and 20.4 m from the side stones, so the threshold must clear 20 m or a camping bot never casts.
const CAST_REACH: f32 = 21.0;

#[derive(Default)]
struct Report {
    joined: bool,
    hits: u32,
    casts: u32,
    live: u32,
    near: u32,
    damage: u64,
    kills: u32,
    deaths: u32,
    pulses: u32,
    on_stone: u32,
    rares: HashSet<u32>,
    max_hp_first: u32,
    max_hp_peak: u32,
    boss_hp_min: u32,
    shrinks: u32,
    boss_deaths: u32,
}

/// A mob entry merged from snapshots the way the game client does: deltas carry only what changed.
fn merge_mobs(mobs: &mut Vec<MobState>, changed: Vec<protocol::MobDelta>, gone: &[u32]) {
    for id in gone {
        mobs.retain(|m| m.id != *id);
    }
    for m in changed {
        let (mx, my) = (m.x as f32 / 100.0, m.y as f32 / 100.0);
        match mobs.iter_mut().find(|x| x.id == m.id) {
            Some(slot) => {
                slot.x = mx;
                slot.y = my;
                slot.hp = m.hp;
                if let Some(r) = &m.rest {
                    slot.max_hp = r.max_hp;
                    slot.kind = r.kind;
                    slot.state = r.state;
                }
            }
            None => mobs.push(MobState {
                id: m.id,
                x: mx,
                y: my,
                hp: m.hp,
                max_hp: m.rest.as_ref().map_or(0, |r| r.max_hp),
                kind: m.rest.as_ref().map_or(0, |r| r.kind),
                state: m.rest.as_ref().map_or(0, |r| r.state),
            }),
        }
    }
}

/// Where to stand to take the boss: its cast reach, but never outside the arena's hit check.
fn stand_point(me: &PlayerState, boss: &MobState, stop_at: f32) -> (f32, f32, f32) {
    botclient::approach(me, boss, stop_at)
}

async fn bot(n: u64, server: String, class: u16, kind: u16, end: Instant) -> Report {
    let mut rep = Report::default();
    let Ok(sock) = UdpSocket::bind("127.0.0.1:0").await else { return rep };
    if sock.connect(&server).await.is_err() {
        return rep;
    }
    let name = format!("pit{n}");
    let _ = sock
        .send(&encode(&ClientMsg::Hello { name: name.clone(), class, token: 0, app: [0; 7] }))
        .await;

    let race = content::class(class).map(|c| c.race).unwrap_or(Race::Atlantean);
    let zone = content::zone::zone_for_race(race);
    let home = zone
        .named
        .iter()
        .find(|&&(k, _, _)| k == kind)
        .map(|&(_, x, y)| (x, y))
        .or_else(|| content::zone::mob_def(kind).map(|_| (0.0, 0.0)))
        .unwrap();
    let (_, stop_at, _) = plan(class);
    let kit = botclient::kit(class);

    let mut buf = [0u8; MAX_PACKET + 64];
    let mut my_id = 0u32;
    let mut seq = 0u32;
    let mut me: Option<PlayerState> = None;
    let mut mobs: Vec<MobState> = Vec::new();
    let mut last_hello = Instant::now();
    // Per-skill readiness: the harness presses the whole base kit, as a player would, instead of one button.
    let mut ready = vec![Instant::now() - Duration::from_secs(5); kit.len()];
    let mut last_heal = Instant::now() - Duration::from_secs(5);
    let mut pulse_until: Option<Instant> = None;
    let mut dead_until: Option<Instant> = None;
    let mut retreating = false;
    let mut boss_was_alive = false;
    let mut prev_max = 0u32;
    let mut inv_seen: HashSet<u32> = HashSet::new();
    // The dev gear set fills the bag during the first seconds at join; only later uids are loot. The server
    // resends the whole bag on every change, so the baseline has to be a set of uids, not one message.
    let mut inv_baseline: HashSet<u32> = HashSet::new();
    let mut joined_at = Instant::now();
    let mut tick = tokio::time::interval(Duration::from_millis(50));

    while Instant::now() < end {
        tokio::select! {
            _ = tick.tick() => {
                let now = Instant::now();
                if !rep.joined {
                    // The join guard admits 50 a tick and drops the rest: retry like a real client.
                    if last_hello.elapsed() > Duration::from_millis(500) {
                        let _ = sock
                            .send(&encode(&ClientMsg::Hello { name: name.clone(), class, token: 0, app: [0; 7] }))
                            .await;
                        last_hello = now;
                    }
                    continue;
                }
                let Some(m) = &me else { continue };
                if m.hp == 0 || dead_until.is_some_and(|d| now < d) {
                    continue;
                }
                dead_until = None;
                let Some(bi) = mobs.iter().position(|x| x.kind == kind) else {
                    // A boss that was alive and then left the view died: the server removes a killed pit boss
                    // from the snapshot instead of sending one hp=0 frame, so the disappearance is the kill.
                    if boss_was_alive {
                        rep.boss_deaths += 1;
                        boss_was_alive = false;
                        prev_max = 0;
                    }
                    // Not in view yet: walk to the spawn point.
                    seq += 1;
                    let (dx, dy) = (home.0 - m.x, home.1 - m.y);
                    let d = dx.hypot(dy);
                    let dir = if d > 3.0 { (dx / d, dy / d) } else { (0.0, 0.0) };
                    let _ = sock.send(&encode(&ClientMsg::Input { seq, dir_x: dir.0, dir_y: dir.1 })).await;
                    continue;
                };

                // Boss max HP: grow-only inside one life; a full-health drop is the spawn's reset, not a shrink.
                let boss = mobs[bi].clone();
                if boss.hp > 0 {
                    if !boss_was_alive {
                        rep.max_hp_first = boss.max_hp;
                    }
                    boss_was_alive = true;
                    rep.max_hp_peak = rep.max_hp_peak.max(boss.max_hp);
                    if prev_max > 0 && boss.max_hp < prev_max && boss.hp != boss.max_hp {
                        rep.shrinks += 1;
                    }
                    prev_max = boss.max_hp;
                    if rep.boss_hp_min == 0 || boss.hp < rep.boss_hp_min {
                        rep.boss_hp_min = boss.hp;
                    }
                } else if boss_was_alive {
                    rep.boss_deaths += 1;
                    boss_was_alive = false;
                    prev_max = 0;
                }

                // Jamu first: a 45% heal taken at 70% keeps the body in the fight.
                if m.hp * 10 < m.max_hp * 7 && last_heal.elapsed() > Duration::from_millis(4000) {
                    seq += 1;
                    let _ = sock.send(&encode(&ClientMsg::Cast { seq, skill: 900, target: 0 })).await;
                    last_heal = now;
                }

                // Below 30%, back out of the boss's reach but stay inside the arena; re-enter at 90%.
                if !retreating && m.hp * 10 < m.max_hp * 3 {
                    retreating = true;
                }
                if retreating && m.hp * 10 >= m.max_hp * 9 {
                    retreating = false;
                }

                // The pulse is telegraphed three seconds ahead through MobCast/Notice; the stone is safe.
                let in_pulse = pulse_until.is_some_and(|u| now < u + Duration::from_millis(1500));
                // The stone is both shelter and firing position: it stands ~20 m from the spawn, inside the
                // skill's reach, so a bot that camps there never runs from a wave it can see coming.
                // One stone for the whole crowd: the one nearest the boss. Stones sit ~32 m apart, so
                // letting every bot pick its own splits the crowd; the boss then chases one cluster and the
                // rest lose their firing line.
                let stone = zone.safe_platforms.iter().min_by(|a, b| {
                    (a.0 - boss.x).hypot(a.1 - boss.y).total_cmp(&(b.0 - boss.x).hypot(b.1 - boss.y))
                });
                // Fire from the stone when the kit reaches from there: centre if it fits, else the point on the
                // platform nearest the boss. A melee kit reaches from neither, so it fights the boss directly
                // and runs back to the stone only for the pulse warning.
                let best_reach = kit.iter().map(|k| k.2).fold(0.0f32, f32::max).min(CAST_REACH);
                let stone_spot = stone.and_then(|&(px, py, r)| {
                    let (dx, dy) = (boss.x - px, boss.y - py);
                    let d = dx.hypot(dy).max(0.001);
                    let feel = best_reach - 1.0;
                    if d <= feel {
                        Some((px, py, 0.4))
                    } else if d - r * 0.95 <= feel {
                        Some((px + dx / d * r * 0.95, py + dy / d * r * 0.95, 0.4))
                    } else {
                        None
                    }
                });
                let mut goal = stone_spot.unwrap_or_else(|| stand_point(m, &boss, stop_at));
                if (in_pulse || retreating) && stone.is_some() {
                    let &(px, py, _) = stone.unwrap();
                    goal = (px, py, 0.4);
                }
                if let Some(&(px, py, r)) = stone {
                    if (m.x - px).hypot(m.y - py) <= r {
                        rep.on_stone += 1;
                    }
                }

                let (dx, dy) = (goal.0 - m.x, goal.1 - m.y);
                let d = dx.hypot(dy);
                let dir = if d > goal.2 { (dx / d, dy / d) } else { (0.0, 0.0) };
                seq += 1;
                let _ = sock.send(&encode(&ClientMsg::Input { seq, dir_x: dir.0, dir_y: dir.1 })).await;
                if in_pulse || retreating || boss.hp == 0 {
                    continue;
                }
                let reach = (boss.x - m.x).hypot(boss.y - m.y);
                rep.live += 1;
                if reach <= CAST_REACH {
                    rep.near += 1;
                }
                for (i, &(sk, cd, range)) in kit.iter().enumerate() {
                    if now < ready[i] || reach > range.min(CAST_REACH) {
                        continue;
                    }
                    seq += 1;
                    let _ = sock.send(&encode(&ClientMsg::Cast { seq, skill: sk, target: boss.id })).await;
                    ready[i] = now + Duration::from_millis(cd);
                    rep.casts += 1;
                    break;
                }
            }
            r = sock.recv(&mut buf) => {
                let Ok(n) = r else { continue };
                match decode::<ServerMsg>(&buf[..n]) {
                    Some(ServerMsg::Welcome { id }) => {
                        if !rep.joined {
                            my_id = id;
                            rep.joined = true;
                            joined_at = Instant::now();
                        }
                    }
                    Some(ServerMsg::Snapshot { players, mobs: ms, .. }) => {
                        me = players.into_iter().find(|p| p.id == my_id);
                        // A keyframe replaces the view wholesale.
                        mobs = ms;
                    }
                    Some(ServerMsg::SnapshotDelta { players, mobs: ms, gone, .. }) => {
                        if let (Some(cur), Some(p)) = (me.as_mut(), players.iter().find(|p| p.id == my_id)) {
                            cur.x = p.x as f32 / 100.0;
                            cur.y = p.y as f32 / 100.0;
                            cur.hp = p.hp;
                        }
                        merge_mobs(&mut mobs, ms, &gone);
                    }
                    Some(ServerMsg::Hit { attacker, damage, kill, .. }) => {
                        if attacker == my_id {
                            rep.hits += 1;
                            rep.damage += damage as u64;
                            if kill {
                                rep.kills += 1;
                            }
                        }
                    }
                    Some(ServerMsg::MobCast { .. }) => {
                        pulse_until = Some(Instant::now() + Duration::from_secs(3));
                        rep.pulses += 1;
                    }
                    Some(ServerMsg::Notice { text, .. }) => {
                        if text.contains("in three") {
                            pulse_until = Some(Instant::now() + Duration::from_secs(3));
                            rep.pulses += 1;
                        }
                    }
                    Some(ServerMsg::Died { respawn_secs }) => {
                        rep.deaths += 1;
                        dead_until = Some(Instant::now() + Duration::from_secs(respawn_secs as u64 + 1));
                    }
                    Some(ServerMsg::Inventory { items, .. }) => {
                        // Gear lands within the first tick or two of a join; the earliest possible pit kill
                        // is tens of seconds away, so a short settle window separates the two cleanly.
                        let settling = Instant::now().saturating_duration_since(joined_at)
                            < Duration::from_secs(10);
                        for it in items {
                            if it.slot == 255 || it.uid == 0 {
                                continue;
                            }
                            if settling {
                                inv_baseline.insert(it.uid);
                            } else if !inv_baseline.contains(&it.uid) {
                                inv_seen.insert(it.uid);
                            }
                        }
                        rep.rares = inv_seen.clone();
                    }
                    _ => {}
                }
            }
        }
    }
    rep
}

#[tokio::main]
async fn main() -> std::io::Result<()> {
    let mut args = std::env::args().skip(1);
    let bots: usize = args.next().and_then(|s| s.parse().ok()).unwrap_or(50);
    let secs: u64 = args.next().and_then(|s| s.parse().ok()).unwrap_or(120);
    let kind: u16 = args
        .next()
        .and_then(|s| s.parse().ok())
        .or_else(|| std::env::var("LEMURIAN_PIT_KIND").ok().and_then(|v| v.parse().ok()))
        .unwrap_or(content::MOB_DWADASA);
    let class: u16 = std::env::var("LEMURIAN_PIT_CLASS")
        .ok()
        .and_then(|v| v.parse().ok())
        .unwrap_or(if kind == content::MOB_SLAG_COLOSSUS { 4 } else { 1 });
    let server = std::env::var("LEMURIAN_SERVER").unwrap_or_else(|_| "127.0.0.1:7777".into());
    let start = Instant::now();
    let end = start + Duration::from_secs(secs);
    println!("pitbot: {bots} bots, class {class}, kind {kind} -> {server} for {secs}s");

    let mut tasks = Vec::new();
    for n in 0..bots as u64 {
        let (s, e) = (server.clone(), end);
        tasks.push(tokio::spawn(bot(n, s, class, kind, e)));
        if n % 50 == 49 {
            tokio::time::sleep(Duration::from_millis(20)).await;
        }
    }
    let mut reports = Vec::new();
    for t in tasks {
        reports.push(t.await.unwrap_or_default());
    }

    let joined = reports.iter().filter(|r| r.joined).count();
    let hits: u32 = reports.iter().map(|r| r.hits).sum();
    let casts: u32 = reports.iter().map(|r| r.casts).sum();
    let live: u32 = reports.iter().map(|r| r.live).sum();
    let near: u32 = reports.iter().map(|r| r.near).sum();
    let damage: u64 = reports.iter().map(|r| r.damage).sum();
    let kills: u32 = reports.iter().map(|r| r.kills).sum();
    let deaths: u32 = reports.iter().map(|r| r.deaths).sum();
    let pulses: u32 = reports.iter().map(|r| r.pulses).sum();
    let on_stone: u32 = reports.iter().map(|r| r.on_stone).sum();
    let rares: usize = reports.iter().map(|r| r.rares.len()).sum();
    let max_first = reports.iter().map(|r| r.max_hp_first).max().unwrap_or(0);
    let max_peak = reports.iter().map(|r| r.max_hp_peak).max().unwrap_or(0);
    let hp_min = reports.iter().map(|r| r.boss_hp_min).filter(|&h| h > 0).min().unwrap_or(0);
    let shrinks: u32 = reports.iter().map(|r| r.shrinks).sum();
    let boss_deaths = reports.iter().map(|r| r.boss_deaths).max().unwrap_or(0);

    println!(
        "FINAL: bots={bots} joined={joined} secs={} casts={casts} live={live} near={near} hits={hits} damage={damage} self_kills={kills} deaths={deaths} \
         boss_deaths={boss_deaths} max_hp_first={max_first} max_hp_peak={max_peak} boss_hp_min={hp_min} shrinks={shrinks} \
         pulses={pulses} on_stone={on_stone} rares={rares}",
        start.elapsed().as_secs()
    );
    let mut bad = Vec::new();
    if shrinks > 0 {
        bad.push(format!("max HP shrank {shrinks} time(s) inside a fight"));
    }
    if boss_deaths > 1 {
        bad.push(format!("the spawn died {boss_deaths} times in one run"));
    }
    if bots >= 40 && secs >= 120 && boss_deaths == 0 {
        bad.push("a crowd of 40+ did not kill the boss".into());
    }
    if !bad.is_empty() {
        println!("FAIL: {}", bad.join("; "));
        std::process::exit(1);
    }
    Ok(())
}
