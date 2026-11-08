//! Headless bot that plays a character's whole starter quest line: talk, accept, work the step, hand in, repeat.
//! Proves movement, aggro, combat, dialogue, channels, choices and quest rules without Unity.
//!
//! Usage: `LEMURIAN_CLASS=1 cargo run -p botclient`; exit code 0 only when the line is finished.
use botclient::{
    approach, dialogue_reply, flee_point, huntable, in_a_duel, nearest_any, nearest_mob, next_giver, next_quest,
    node_guard, npc_pos, plan, pressing, Track,
};
use content::story::{self, Step};
use protocol::{decode, encode, ClientMsg, MobState, PlayerState, ServerMsg};
use std::collections::HashMap;
use std::time::Duration;
use tokio::net::UdpSocket;

#[tokio::main]
async fn main() -> std::io::Result<()> {
    let server = std::env::var("LEMURIAN_SERVER").unwrap_or_else(|_| "127.0.0.1:7777".into());
    let sock = UdpSocket::bind("127.0.0.1:0").await?;
    sock.connect(&server).await?;
    let class: u16 = std::env::var("LEMURIAN_CLASS")
        .ok()
        .and_then(|v| v.parse().ok())
        .unwrap_or(1);
    let seconds: u64 = std::env::var("LEMURIAN_SECS")
        .ok()
        .and_then(|v| v.parse().ok())
        .unwrap_or(900);
    let (skill, stop_at, hard_cap) = plan(class);
    let deadline = tokio::time::Instant::now() + Duration::from_secs(seconds.min(hard_cap));
    sock.send(&encode(&ClientMsg::Hello {
        name: "bot".into(),
        class,
        token: std::env::var("LEMURIAN_TOKEN").ok().and_then(|v| v.parse().ok()).unwrap_or(0),
        app: [0; 7],
    }))
    .await?;

    let mut buf = [0u8; 1500];
    let mut my_id = 0;
    let mut seq = 0u32;
    let mut me: Option<PlayerState> = None;
    let mut mobs: Vec<MobState> = Vec::new();
    let mut npcs: HashMap<u32, (f32, f32)> = HashMap::new();
    let mut kind_level: HashMap<u16, u8> = HashMap::new();
    let mut track: HashMap<u16, Track> = HashMap::new();
    let mut order: Vec<u16> = Vec::new();
    let mut done = 0usize;
    let mut finished: std::collections::HashSet<u16> = std::collections::HashSet::new();
    let (mut kills, mut hits) = (0, 0);
    let mut last_cast = tokio::time::Instant::now() - Duration::from_secs(5);
    let mut last_heal = tokio::time::Instant::now() - Duration::from_secs(5);
    let mut last_report = tokio::time::Instant::now() - Duration::from_secs(5);
    let mut last_talk = tokio::time::Instant::now() - Duration::from_secs(5);
    let mut told = std::collections::HashSet::new();
    // A monster that eats blows for half a minute without dying is not the fight this bot wants: it is a
    // mistargeted elite or a boss. Such an id is left alone for a while so the grind can move on.
    let mut engaged: Option<(u32, tokio::time::Instant, u32)> = None;
    // When the next Colossus lava pulse lands, from its three-breath warning. Standing off the stone costs 45%.
    let mut pulse_at: Option<tokio::time::Instant> = None;
    // Hysteresis for a bad fight: run to 90% hp, not back in at 60%, or a campful of chasers never lets go.
    // The escape point is held rather than recomputed every tick: a goal that hops with the nearest chaser
    // makes the body wobble inside the camp until the next hit lands.
    let mut fleeing = false;
    let mut flee_to: Option<(f32, f32)> = None;
    let mut barred: HashMap<u32, tokio::time::Instant> = HashMap::new();
    let mut tick = tokio::time::interval(Duration::from_millis(50));

    // End when the whole line is done: every quest we accepted has status 2 and none is on offer.
    let mut all_done = false;
    while tokio::time::Instant::now() < deadline && !all_done {
        tokio::select! {
            _ = tick.tick() => {
                let Some(m) = &me else { continue };
                all_done = done >= 6 && track.is_empty();
                if all_done { break; }
                if m.hp == 0 { continue; } // fallen: the server carries the body back to the hub by itself
                // Jamu is the one shared heal (skill 900): drink it before the next blow lands. It is drunk at 70%,
                // not at the 60% retreat line: the same threshold for both meant the body turned to run and the
                // heal landed on the way out, so at the Cold Hearth's six-imp camp every flight wasted a whole
                // clearing and the camp respawned behind it. A 45% heal taken at 70% keeps the fight going.
                if m.hp * 10 < m.max_hp * 7 && last_heal.elapsed() > Duration::from_millis(4000) {
                    seq += 1;
                    sock.send(&encode(&ClientMsg::Cast { seq, skill: 900, target: 0 })).await?;
                    last_heal = tokio::time::Instant::now();
                }

                let now = tokio::time::Instant::now();
                barred.retain(|_, until| *until > now);
                // What is worth doing right now? A ready hand-in first, then an unready step.
                let mut goal: Option<(f32, f32, f32)> = None;
                // 0 = talk to the quest's own giver or turn-in NPC, 1/2 = cast at a mob, 3 = talk to the line's next giver.
                let mut act: Option<(u8, u32)> = None;
                for qid in &order {
                    let Some(t) = track.get(qid) else { continue };
                    if t.status == 1 {
                        let def = story::quest(*qid);
                        let npc = def.map_or(0, |d| d.turn_in as u32);
                        let at = match npc_pos(npc, &npcs) {
                            Some(p) => p,
                            None => (t.x, t.y),
                        };
                        goal = Some((at.0, at.1, 2.5));
                        act = Some((0, *qid as u32));
                        break;
                    }
                    if t.status != 0 { continue; }
                    // The server sends the step's own words, so the step is found by them: the id alone does not
                    // say which of the quest's steps is running.
                    let current = story::quest(*qid).and_then(|d| {
                        d.steps.iter().find(|s| s.text == t.text).map(|s| s.step)
                    });
                    match current {
                        Some(Step::Kill { mob, .. }) | Some(Step::Collect { mob, .. }) => {
                            // A body already on top of the bot comes first, even when it is not the step's mark:
                            // the walk to a marked kill that passes through a camp ends with six blades in the
                            // back (quest 2005's duel ground sat inside the clansmen's reach).
                            if let Some(n) = pressing(&mobs, mob, m, &barred)
                                .or_else(|| nearest_mob(&mobs, mob, m, &barred))
                            {
                                goal = Some(approach(m, n, stop_at));
                                act = Some((1, n.id));
                            } else if t.radius > 0.0 {
                                // None in sight: the server's target is the nearest spawn cluster, so walk there.
                                goal = Some((t.x, t.y, 4.0));
                            }
                        }
                        Some(Step::Cast { .. }) => {
                            if let Some(n) = nearest_any(&mobs, m, &barred) {
                                goal = Some(approach(m, n, stop_at));
                                act = Some((2, n.id));
                            }
                        }
                        Some(Step::Channel { node, .. }) => {
                            // A channel begins with a touch on the node itself; standing nearby does nothing.
                            // Damage knocks the thread loose exactly as movement does (a hit takes the
                            // channel at world.rs `hurt_player`), so the ground is cleared first. The Cold
                            // Hearth sits inside the slag imps' patrol, and channelling between their blows
                            // never lasts three seconds. The wave the channel itself wakes only rises once
                            // the thread lands, so it cannot interrupt the channel that calls it.
                            let node_id = story::NODE_BASE + node as u32;
                            if let Some(n) = node_guard(&mobs, (t.x, t.y), m, &barred) {
                                goal = Some(approach(m, n, stop_at));
                                act = Some((1, n.id));
                            } else {
                                goal = Some((t.x, t.y, (t.radius * 0.5).clamp(0.6, 3.0)));
                                act = Some((4, node_id));
                            }
                        }
                        _ if t.radius > 0.0 => {
                            // A mark to reach or a banner to run through. The server counts these on position
                            // alone, and a Run step is on a two-minute clock: stopping to clear the mobs near a
                            // banner is how this bot failed the ridge twice. Only channels need the ground held.
                            goal = Some((t.x, t.y, (t.radius * 0.5).clamp(0.6, 3.0)));
                            act = Some((0, *qid as u32));
                        }
                        _ => {}
                    }
                    if goal.is_some() { break; }
                }
                // Nothing active to work: walk to the giver of the line's next quest and talk.
                if goal.is_none() {
                    // The line gates itself on level: when the next quest is out of reach, hunt something fair.
                    let next_def = next_quest(class, &finished);
                    let gated = next_def.is_some_and(|d| d.level as u32 > m.level as u32);
                    let hunt = if gated { huntable(&mobs, &kind_level, m, &barred) } else { None };
                    if let Some(n) = hunt {
                        goal = Some(approach(m, n, stop_at));
                        act = Some((2, n.id));
                    } else if let Some(npc) = next_giver(class, &finished) {
                        if let Some((nx, ny)) = npc_pos(npc, &npcs) {
                            goal = Some((nx, ny, 2.5));
                            act = Some((3, npc));
                        }
                    }
                }

                // Below the Jamu line with a mob in reach, leave the fight before touching a node or a step.
                // Keep running to 90%: retreating nine metres out of a camp of deserters and re-engaging at 60% is
                // a livelock — the whole camp is still inside its aggro radius and the body never gets to heal.
                // A duel is the exception: its blows floor HP at 1 and cannot kill, so running away only lets the
                // duelist walk home and heal. The first live run of Garudhar quest 2005 spent two full retreat-and-
                // return cycles on the Rim without landing the last hundred points.
                if !fleeing && !in_a_duel(&mobs, m) && m.hp * 5 < m.max_hp * 3 {
                    // Far enough that the chase crosses the mobs' own leash (30 m for camp trash), so they
                    // give up and the body is out of combat long enough to heal.
                    if let Some((fx, fy)) = flee_point(m, &mobs, &barred) {
                        flee_to = Some((fx, fy));
                        fleeing = true;
                    }
                }
                if fleeing && m.hp * 10 >= m.max_hp * 9 {
                    fleeing = false;
                    flee_to = None;
                }
                if fleeing {
                    match flee_to {
                        Some((fx, fy)) => {
                            // A chaser that reaches the escape point forces a fresh ring point. The old 22 m push
                            // along "away from the mob" clamped into the map corner, where a chaser coming from
                            // inside the map left the body standing still and taking blows until Jamu saved it.
                            if let Some(n) = nearest_any(&mobs, m, &barred) {
                                let d = (m.x - n.x).hypot(m.y - n.y);
                                if d < 12.0 {
                                    if let Some(p) = flee_point(m, &mobs, &barred) {
                                        flee_to = Some(p);
                                    }
                                }
                            }
                            let (fx, fy) = flee_to.unwrap_or((fx, fy));
                            goal = Some((fx, fy, 0.8));
                            act = None;
                        }
                        None => fleeing = false,
                    }
                }

                // The Colossus' pulse hits everyone off a stone platform. The warning names the danger, and the
                // circles are the same ones the server checks, so stand on the nearest one until the wave passes.
                // This outranks fleeing: a 45% hit is lethal at the hp that starts a retreat, and the platform is safe.
                if let Some(at) = pulse_at {
                    if now < at + Duration::from_millis(1500) {
                        let race = if class <= 3 { content::Race::Atlantean } else { content::Race::Garudhar };
                        let z = content::zone::zone_for_race(race);
                        if let Some(&(px, py, _)) = z.safe_platforms.iter().min_by(|a, b| {
                            (a.0 - m.x).hypot(a.1 - m.y).total_cmp(&(b.0 - m.x).hypot(b.1 - m.y))
                        }) {
                            goal = Some((px, py, 0.4));
                            act = None;
                        }
                    }
                }

                if std::env::var("LEMURIAN_DEBUG").is_ok() && last_report.elapsed() > Duration::from_secs(5) {
                    last_report = tokio::time::Instant::now();
                    println!("@({:.0},{:.0}) hp {}/{} mobs {} act {:?} goal {:?}", m.x, m.y, m.hp, m.max_hp, mobs.len(), act, goal);
                }
                match act {
                    Some((kind, id)) if kind == 1 || kind == 2 => {
                        // Bar a target only when the fight is not progressing. A flat 25 s clock barred Sarwana at
                        // 590 of 750 hp — and a boss needs far longer — so any drop in its hp restarts the clock.
                        let hp = mobs.iter().find(|x| x.id == id).map_or(0, |x| x.hp);
                        match engaged {
                            Some((gid, since, hp0)) if gid == id => {
                                if hp < hp0 {
                                    engaged = Some((id, now, hp));
                                } else if since.elapsed() > Duration::from_secs(25) {
                                    barred.insert(id, now + Duration::from_secs(60));
                                    engaged = None;
                                }
                            }
                            _ => engaged = Some((id, now, hp)),
                        }
                    }
                    _ => engaged = None,
                }
                let Some((gx, gy, stop)) = goal else { continue };
                let (dx, dy) = (gx - m.x, gy - m.y);
                let d = dx.hypot(dy);
                let dir = if d > stop { (dx / d, dy / d) } else { (0.0, 0.0) };
                seq += 1;
                sock.send(&encode(&ClientMsg::Input { seq, dir_x: dir.0, dir_y: dir.1 })).await?;
                if d > stop { continue; }

                match act {
                    Some((0, qid)) => {
                        if last_talk.elapsed() < Duration::from_millis(600) { continue; }
                        let Some(def) = story::quest(qid as u16) else { continue };
                        // Ready to hand in: the turn-in NPC. Otherwise a step with a place is worked by standing on it.
                        let ready = track.get(&(qid as u16)).is_some_and(|t| t.status == 1);
                        if !ready { continue; }
                        seq += 1;
                        sock.send(&encode(&ClientMsg::Interact {
                            seq, target: story::NPC_BASE + def.turn_in as u32,
                        })).await?;
                        last_talk = tokio::time::Instant::now();
                    }
                    Some((4, node)) => {
                        if last_talk.elapsed() < Duration::from_millis(1000) { continue; }
                        seq += 1;
                        sock.send(&encode(&ClientMsg::Interact { seq, target: node })).await?;
                        last_talk = tokio::time::Instant::now();
                    }
                    Some((3, npc)) => {
                        if last_talk.elapsed() < Duration::from_millis(600) { continue; }
                        seq += 1;
                        sock.send(&encode(&ClientMsg::Interact { seq, target: npc })).await?;
                        last_talk = tokio::time::Instant::now();
                    }
                    Some((_, mob)) => {
                        if last_cast.elapsed() < Duration::from_millis(1600) { continue; }
                        seq += 1;
                        sock.send(&encode(&ClientMsg::Cast { seq, skill, target: mob })).await?;
                        last_cast = tokio::time::Instant::now();
                    }
                    None => {}
                }
            }
            r = sock.recv(&mut buf) => {
                let Ok(n) = r else { continue };
                match decode::<ServerMsg>(&buf[..n]) {
                    Some(ServerMsg::Welcome { id }) => { my_id = id; println!("welcome id={id}"); }
                    Some(ServerMsg::Npcs { npcs: ns, .. }) => {
                        for n in ns { npcs.insert(n.id, (n.x, n.y)); }
                    }
                    Some(ServerMsg::Zone { mobs: ks, .. }) => {
                        for k in ks { kind_level.insert(k.kind, k.level); }
                    }
                    Some(ServerMsg::Snapshot { players, mobs: ms, .. }) => {
                        me = players.into_iter().find(|p| p.id == my_id);
                        mobs = ms;
                    }
                    // After the keyframe the server only sends differences: merge them the way the game client does.
                    Some(ServerMsg::SnapshotDelta { players, mobs: ms, gone, .. }) => {
                        if let (Some(cur), Some(p)) = (me.as_mut(), players.iter().find(|p| p.id == my_id)) {
                            cur.x = p.x as f32 / 100.0;
                            cur.y = p.y as f32 / 100.0;
                            cur.hp = p.hp;
                        }
                        for id in gone { mobs.retain(|m| m.id != id); }
                        for m in ms {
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
                    Some(ServerMsg::Dialogue { speaker, lines, action, quest, reward, .. }) => {
                        if told.insert(quest) {
                            println!("{speaker}: {}", lines.join(" "));
                        }
                        let Some(def) = story::quest(quest) else { continue };
                        if action == 1 {
                            seq += 1;
                            sock.send(&encode(&ClientMsg::Accept { seq, quest })).await?;
                        } else if action == 2 {
                            println!("reward: {reward}");
                        } else if action == 3 {
                            let labels: Vec<&str> = reward.split('|').collect();
                            println!("choice: {} (taking {})", labels.join(" / "), labels.first().unwrap_or(&"-"));
                        }
                        if let Some(reply) = dialogue_reply(action, def.choices.len(), seq + 1, quest) {
                            seq += 1;
                            sock.send(&encode(&reply)).await?;
                        }
                    }
                    Some(ServerMsg::QuestLog { quest, title, text, progress, goal: g, status, x, y, radius }) => {
                        println!("quest {quest} [{title}] {text} {progress}/{g} status={status}");
                        if order.last() != Some(&quest) && !order.contains(&quest) { order.push(quest); }
                        if status == 2 {
                            done += 1;
                            finished.insert(quest);
                            track.remove(&quest);
                            println!("finished {done} of 6: {title}");
                            order.retain(|q| *q != quest);
                            if done >= 6 && track.is_empty() { break; }
                        } else {
                            let t = track.entry(quest).or_insert(Track {
                                text: String::new(), progress: 0, goal: 0, status: 0, x: 0.0, y: 0.0, radius: 0.0,
                            });
                            t.text = text; t.progress = progress; t.goal = g; t.status = status;
                            t.x = x; t.y = y; t.radius = radius;
                        }
                    }
                    Some(ServerMsg::Hit { attacker, damage, kill, .. }) if attacker == my_id => {
                        hits += 1;
                        if kill { kills += 1; }
                        println!("hit for {damage}{}", if kill { " KILL" } else { "" });
                    }
                    Some(ServerMsg::Notice { text, .. }) => {
                        if text.contains("Lava pulse in three") {
                            pulse_at = Some(tokio::time::Instant::now() + Duration::from_secs(3));
                        }
                        println!("* {text}");
                    }
                    Some(ServerMsg::SelfState { hp, max_hp, level, .. }) => {
                        if level > 1 { println!("level {level}, hp {hp}/{max_hp}"); }
                    }
                    other => { if std::env::var("LEMURIAN_DEBUG").is_ok() { println!("msg {other:?}"); } }
                }
            }
        }
    }

    let left: Vec<u16> = order.clone();
    println!(
        "done: quests={done}/6 hits={hits} kills={kills} still_open={left:?} npcs={}",
        npcs.len()
    );
    if done >= 6 {
        Ok(())
    } else {
        std::process::exit(1)
    }
}
