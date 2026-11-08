//! Shared bot helpers: the quest-line bot (`src/main.rs`) and the pit load test (`src/bin/pitbot.rs`) both
//! steer a headless body with the same pure functions, so the steering rules live here and stay testable.
//!
//! Everything in this module is pure: given the latest snapshot, say where to walk and what to cast. The
//! network loop stays in each binary.
use protocol::{MobState, PlayerState};
use std::collections::HashMap;

/// (first attack skill, reach at which the bot stops to cast, seconds the line may take) for a class.
pub fn plan(class: u16) -> (u16, f32, u64) {
    match class {
        2 | 6 => (301, 12.0, 2400), // Weave: Spark Dart, ranged
        3 | 4 => (101, 2.0, 2400),  // Blade: Rising Cut, melee
        _ => (201, 16.0, 2400),     // Bolt: Piercing Shot
    }
}

/// The base-job kit every character has at level 1, as (skill, cooldown ms, range m). A load-test bot presses
/// all three buttons the way a player would; the wave-2 skills are gated at level 27 and stay out of the harness.
pub fn kit(class: u16) -> &'static [(u16, u64, f32)] {
    match content::base_job(class) {
        content::JOB_BLADE => &[(101, 2000, 3.0), (102, 8000, 4.0), (103, 12000, 9.0)],
        content::JOB_WEAVE => &[(301, 2000, 18.0), (302, 12000, 16.0), (303, 15000, 20.0)],
        _ => &[(201, 1500, 22.0), (202, 12000, 24.0), (203, 12000, 16.0)],
    }
}

/// The log entry the server last sent for one quest.
#[derive(Clone)]
pub struct Track {
    pub text: String,
    pub progress: u32,
    pub goal: u32,
    pub status: u8,
    pub x: f32,
    pub y: f32,
    pub radius: f32,
}

/// The next quest this character has not finished, in the line's own order.
pub fn next_quest(class: u16, finished: &std::collections::HashSet<u16>) -> Option<&'static content::story::QuestDef> {
    let race = if class <= 3 { content::Race::Atlantean } else { content::Race::Garudhar };
    content::story::QUESTS.iter().find(|q| q.race == race && !finished.contains(&q.id))
}

/// The giver of that quest, as an entity id.
pub fn next_giver(class: u16, finished: &std::collections::HashSet<u16>) -> Option<u32> {
    next_quest(class, finished).map(|q| content::story::NPC_BASE + q.giver as u32)
}

/// The nearest living monster worth experience at this level: one no more than a level above the bot, so the
/// grind does not turn into a corpse run. Falls back to the nearest of any kind when nothing fair is up.
pub fn huntable<'a>(
    mobs: &'a [MobState],
    levels: &HashMap<u16, u8>,
    me: &PlayerState,
    barred: &HashMap<u32, tokio::time::Instant>,
) -> Option<&'a MobState> {
    // Level first, distance second: a level+1 mob pays roughly double, and a few seconds of walking costs less
    // than another kill. Nearest-only used to keep the grind on starter hares long after they stopped paying.
    let fair = mobs
        .iter()
        .filter(|m| m.hp > 0 && !barred.contains_key(&m.id) && levels.get(&m.kind).is_some_and(|&l| l <= me.level.saturating_add(1)))
        .max_by(|a, b| {
            let la = levels.get(&a.kind).copied().unwrap_or(0);
            let lb = levels.get(&b.kind).copied().unwrap_or(0);
            la.cmp(&lb).then_with(|| {
                let da = (a.x - me.x).hypot(a.y - me.y);
                let db = (b.x - me.x).hypot(b.y - me.y);
                db.total_cmp(&da)
            })
        });
    fair.or_else(|| nearest_any(mobs, me, barred))
}

/// Where an NPC stands: the server's marker list when it has arrived, the content table before that.
pub fn npc_pos(entity: u32, seen: &HashMap<u32, (f32, f32)>) -> Option<(f32, f32)> {
    seen.get(&entity).copied().or_else(|| {
        content::story::npc((entity.checked_sub(content::story::NPC_BASE)?) as u16).map(|n| (n.x, n.y))
    })
}

pub fn nearest_mob<'a>(
    mobs: &'a [MobState],
    kind: u16,
    me: &PlayerState,
    barred: &HashMap<u32, tokio::time::Instant>,
) -> Option<&'a MobState> {
    mobs.iter()
        .filter(|x| x.kind == kind && x.hp > 0 && !barred.contains_key(&x.id))
        .min_by(|a, b| {
            (a.x - me.x).hypot(a.y - me.y).total_cmp(&(b.x - me.x).hypot(b.y - me.y))
        })
}

/// A ranged bot shoots from just inside its reach and steps back when a monster closes; a melee one walks in.
pub fn approach(me: &PlayerState, mob: &MobState, stop_at: f32) -> (f32, f32, f32) {
    let (dx, dy) = (mob.x - me.x, mob.y - me.y);
    let d = dx.hypot(dy);
    if d < 0.1 { return (mob.x, mob.y, stop_at); }
    if stop_at > 5.0 && d < stop_at * 0.55 {
        let back = 7.0;
        return (me.x - dx / d * back, me.y - dy / d * back, 0.5);
    }
    (mob.x, mob.y, stop_at)
}

/// An escape point on a 24 m ring, scoring each of 16 directions by its distance to the nearest mob still
/// worth fleeing, and keeping the point inside the map. A single "away from the nearest mob" vector clamps
/// into a corner; when the chaser arrives from the map side the body then stands at the edge taking blows.
pub fn flee_point(me: &PlayerState, mobs: &[MobState], barred: &HashMap<u32, tokio::time::Instant>) -> Option<(f32, f32)> {
    let near: Vec<&MobState> = mobs
        .iter()
        .filter(|x| x.hp > 0 && !barred.contains_key(&x.id) && (x.x - me.x).hypot(x.y - me.y) < 40.0)
        .collect();
    if near.is_empty() {
        return None;
    }
    let mut best = (me.x, me.y);
    let mut best_score = f32::NEG_INFINITY;
    for k in 0..16 {
        let a = k as f32 * std::f32::consts::TAU / 16.0;
        let px = (me.x + a.cos() * 24.0).clamp(-92.0, 92.0);
        let py = (me.y + a.sin() * 24.0).clamp(-92.0, 92.0);
        let score = near.iter().map(|n| (px - n.x).hypot(py - n.y)).fold(f32::INFINITY, f32::min);
        if score > best_score {
            best_score = score;
            best = (px, py);
        }
    }
    Some(best)
}

/// The nearest live mob standing close enough to a channel node to break the thread with a blow. A hit takes
/// the channel server-side, so anything inside this ring is fought before the palm touches the stone. The
/// ring is 20 m, not the imps' own 14 m aggro: a mob trailing at 15-19 m does not aggro on the node, but it is
/// already chasing the body and reaches it inside the five-breath channel (3 m/s), and the bot's answer to a
/// guard entering the old 14 m ring was to walk at it — which broke the channel itself with "You moved". At
/// 20 m, anything left outside takes ~6.7 s to arrive, longer than the channel. The dormant forge wave sits
/// at hp 0 until the channel lands and is therefore never a guard.
///
/// The ring alone is too broad: distance is not intent. The Weeping Core's neighbour camp (Arca Karat at
/// 64,64, radius 10, aggro 8) stands 19.4 m out — just past the content rule's two-metre clearance — and an
/// idle body there does not aggro on the node. Walking at it to clear the ring pulled the whole camp instead;
/// the level-3 Weave spent its entire twenty-minute run doing that and never landed the ten-breath channel.
/// A guard must therefore be coming (`state` 1 chasing / 2 attacking) or stand close enough that its own
/// aggro covers the node. Anything else is scenery.
pub fn node_guard<'a>(
    mobs: &'a [MobState],
    node: (f32, f32),
    me: &PlayerState,
    barred: &HashMap<u32, tokio::time::Instant>,
) -> Option<&'a MobState> {
    mobs.iter()
        .filter(|x| {
            if x.hp == 0 || barred.contains_key(&x.id) {
                return false;
            }
            let d = (x.x - node.0).hypot(x.y - node.1);
            if d >= 20.0 {
                return false;
            }
            x.state != 0 || d <= content::zone::mob_def(x.kind).map_or(0.0, |def| def.aggro)
        })
        .min_by(|a, b| {
            (a.x - me.x)
                .hypot(a.y - me.y)
                .total_cmp(&(b.x - me.x).hypot(b.y - me.y))
        })
}

/// True while a live duel opponent stands in reach and nothing else does. A duel cannot kill (the server floors
/// the player's HP at 1), so the ordinary retreat rule is wrong there: leaving the Rim lets the duelist return
/// home and heal. Any other body in reach spoils it — a clansman can kill, and the bot must still run from that.
pub fn in_a_duel(mobs: &[MobState], me: &PlayerState) -> bool {
    let mut duel = false;
    for x in mobs {
        if x.hp == 0 || (x.x - me.x).hypot(x.y - me.y) >= 15.0 {
            continue;
        }
        match content::zone::mob_def(x.kind) {
            Some(def) if def.duel => duel = true,
            _ => return false,
        }
    }
    duel
}

/// The nearest live mob already within a few paces of the bot that is not the step's mark. Six rebels pressing
/// on the body outrank a duelist thirty paces away.
pub fn pressing<'a>(
    mobs: &'a [MobState],
    wanted: u16,
    me: &PlayerState,
    barred: &HashMap<u32, tokio::time::Instant>,
) -> Option<&'a MobState> {
    mobs.iter()
        .filter(|x| {
            x.hp > 0
                && x.kind != wanted
                && !barred.contains_key(&x.id)
                && (x.x - me.x).hypot(x.y - me.y) < 6.0
        })
        .min_by(|a, b| {
            (a.x - me.x)
                .hypot(a.y - me.y)
                .total_cmp(&(b.x - me.x).hypot(b.y - me.y))
        })
}

/// What the bot answers to an NPC line. `action` 1 is an offer, 2 a hand-in, 3 a moral fork whose labels the
/// server puts in `reward` (a hand-in for a quest with choices is never sent as 2). The reply lives here, where a
/// test can hold it: the first version of the dialogue loop only knew actions 1 and 2, so at Garudhar quest 2004
/// the bot reopened Jayanti's fork until the run's deadline. The first side is taken every time — the bot proves
/// the path, not the taste.
pub fn dialogue_reply(action: u8, choices: usize, seq: u32, quest: u16) -> Option<protocol::ClientMsg> {
    use protocol::ClientMsg;
    match action {
        1 => Some(ClientMsg::Accept { seq, quest }),
        2 if choices == 0 => Some(ClientMsg::TurnIn { seq, quest }),
        2 | 3 => Some(ClientMsg::Choose { seq, quest, choice: 0 }),
        _ => None,
    }
}

pub fn nearest_any<'a>(mobs: &'a [MobState], me: &PlayerState, barred: &HashMap<u32, tokio::time::Instant>) -> Option<&'a MobState> {
    mobs.iter().filter(|x| x.hp > 0 && !barred.contains_key(&x.id)).min_by(|a, b| {
        (a.x - me.x).hypot(a.y - me.y).total_cmp(&(b.x - me.x).hypot(b.y - me.y))
    })
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::time::Duration;

    fn me_at(x: f32, y: f32) -> PlayerState {
        PlayerState {
            id: 1,
            x,
            y,
            hp: 100,
            max_hp: 400,
            level: 9,
            class: 1,
            look: [0; 7],
            app: [0; 7],
        }
    }

    fn mob_at(id: u32, x: f32, y: f32) -> MobState {
        MobState { id, x, y, hp: 100, max_hp: 100, kind: 1, state: 1 }
    }

    #[test]
    fn a_chaser_in_the_corner_does_not_pin_the_flee() {
        // The old vector pushed "away from the mob" into the map edge and clamped there: with the boss
        // standing inside the map the body never moved and took hits until Jamu. The ring point must stay inside.
        let me = me_at(-95.0, -95.0);
        let mobs = [mob_at(7, -92.0, -92.0)];
        let (fx, fy) = flee_point(&me, &mobs, &HashMap::new()).expect("a mob in reach");
        assert!((-92.0..=92.0).contains(&fx) && (-92.0..=92.0).contains(&fy), "escape point {fx},{fy} is off the map");
        assert!((fx - me.x).hypot(fy - me.y) > 10.0, "escape point did not move");
        assert!((fx - mobs[0].x).hypot(fy - mobs[0].y) > 10.0, "escape point stays in the chaser's reach");
    }

    #[test]
    fn the_flee_avoids_the_whole_camp_not_only_the_nearest_body() {
        let me = me_at(0.0, 0.0);
        let mobs = [mob_at(1, 6.0, 0.0), mob_at(2, 0.0, 6.0), mob_at(3, -6.0, 0.0)];
        let (fx, fy) = flee_point(&me, &mobs, &HashMap::new()).expect("mobs around");
        // Straight south is the only gap; a point due south should beat one at the midpoint of the ring.
        assert!(fy < -15.0, "escape point {fx},{fy} ran into the camp");
    }

    #[test]
    fn a_duel_opponent_in_reach_cancels_the_retreat() {
        // The duelist floors HP at 1, so fleeing cannot save the body; it only hands the duelist a walk home.
        let me = me_at(-44.0, -50.0);
        let duelist = MobState {
            id: 9,
            x: -46.0,
            y: -50.0,
            hp: 600,
            max_hp: 600,
            kind: content::MOB_REBEL_DUELIST,
            state: 1,
        };
        assert!(in_a_duel(&[duelist.clone()], &me), "the duelist beside the body is a duel");
        assert!(!in_a_duel(&[mob_at(10, -45.0, -50.0)], &me), "an ordinary beast does not cancel the retreat");
        let clansman = MobState {
            id: 11,
            x: -48.0,
            y: -51.0,
            hp: 330,
            max_hp: 330,
            kind: content::MOB_REBEL_CLANSMAN,
            state: 1,
        };
        assert!(
            !in_a_duel(&[duelist.clone(), clansman], &me),
            "a clansman in reach can kill, so the retreat still applies"
        );
        let gone = MobState { x: -80.0, ..duelist };
        assert!(!in_a_duel(&[gone], &me), "a duelist out of reach is not the fight");
    }

    #[test]
    fn a_body_on_top_of_the_bot_outranks_the_steps_mark() {
        // The marked duelist stood thirty paces off while clansmen pressed in; nearest_mob only ever saw its own
        // kind, so the bot took six backs' worth of blows on the way. Anything within six paces is fought first.
        let me = me_at(-44.0, -50.0);
        let duelist = MobState {
            id: 9,
            x: -62.0,
            y: -50.0,
            hp: 600,
            max_hp: 600,
            kind: content::MOB_REBEL_DUELIST,
            state: 1,
        };
        let clansman = MobState {
            id: 11,
            x: -47.0,
            y: -49.0,
            hp: 330,
            max_hp: 330,
            kind: content::MOB_REBEL_CLANSMAN,
            state: 1,
        };
        assert_eq!(
            pressing(&[duelist.clone(), clansman], content::MOB_REBEL_DUELIST, &me, &HashMap::new()).map(|x| x.id),
            Some(11)
        );
        assert!(
            pressing(&[duelist], content::MOB_REBEL_DUELIST, &me, &HashMap::new()).is_none(),
            "the mark itself is not a pressing body"
        );
    }

    #[test]
    fn every_dialogue_action_the_server_sends_gets_a_reply() {
        // Quest 2004's moral fork arrives as action 3; an arm that only knew 1 and 2 left the bot talking to
        // Jayanti until the deadline, so the routing itself is pinned here.
        assert!(matches!(dialogue_reply(1, 0, 7, 2004), Some(protocol::ClientMsg::Accept { quest: 2004, seq: 7 })));
        assert!(matches!(dialogue_reply(2, 0, 8, 2001), Some(protocol::ClientMsg::TurnIn { quest: 2001, .. })));
        assert!(matches!(dialogue_reply(2, 2, 9, 2004), Some(protocol::ClientMsg::Choose { choice: 0, .. })));
        assert!(matches!(dialogue_reply(3, 2, 10, 2004), Some(protocol::ClientMsg::Choose { quest: 2004, choice: 0, .. })));
        assert!(dialogue_reply(0, 0, 11, 2004).is_none(), "plain talk needs no reply");
    }

    #[test]
    fn a_mob_beside_the_channel_node_is_fought_before_the_palm_is_set() {
        // The Cold Hearth channel broke every three seconds because slag imps were hitting the body. A hit
        // takes the channel, so a live mob inside the ring must win over the node; one outside it may not.
        let me = me_at(54.0, 42.0);
        let node = (54.0, 42.0);
        let near = [mob_at(21, 70.0, 42.0), mob_at(22, 50.0, 40.0)];
        assert_eq!(node_guard(&near, node, &me, &HashMap::new()).map(|x| x.id), Some(22));
        let far = [mob_at(23, 76.0, 42.0)];
        assert!(node_guard(&far, node, &me, &HashMap::new()).is_none(), "a far mob cannot break the channel");
        let mut barred = HashMap::new();
        barred.insert(22, tokio::time::Instant::now() + Duration::from_secs(60));
        let solo = [mob_at(22, 50.0, 40.0)];
        assert!(node_guard(&solo, node, &me, &barred).is_none(), "a barred mob is not re-engaged");
    }

    #[test]
    fn an_idle_camp_just_outside_its_reach_does_not_pin_the_channel() {
        // The Weeping Core (60,43) has an Arca Karat camp (64,64, radius 10, aggro 9) whose near edge stands
        // ~19 m out: inside the 20 m ring, outside the camp's own reach of the node. A level-3 Weave walked
        // into it to "clear" the ring, pulled the camp, fled, and never channelled for twenty minutes.
        let me = me_at(60.0, 43.0);
        let node = (60.0, 43.0);
        let idle_at = |id, x, y, state| MobState {
            id,
            x,
            y,
            hp: 100,
            max_hp: 100,
            kind: content::MOB_ARCA_KARAT,
            state,
        };
        let idle = [idle_at(31, 64.0, 62.0, 0)];
        assert!(node_guard(&idle, node, &me, &HashMap::new()).is_none(), "an idle camp is scenery, not a guard");
        let coming = [idle_at(31, 64.0, 62.0, 1)];
        assert_eq!(
            node_guard(&coming, node, &me, &HashMap::new()).map(|x| x.id),
            Some(31),
            "a body already chasing must be cleared first"
        );
        let in_reach = [idle_at(32, 60.0, 51.0, 0)];
        assert_eq!(
            node_guard(&in_reach, node, &me, &HashMap::new()).map(|x| x.id),
            Some(32),
            "an idle body whose aggro covers the node will aggro the moment the palm lands"
        );
    }
}
