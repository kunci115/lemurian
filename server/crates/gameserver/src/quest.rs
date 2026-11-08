//! Quest progress. Server-owned: no client message can set progress, steps or flags.
//! Quests are lists of steps; the current step advances when its goal is reached, and the
//! quest becomes `ready` (to turn in) after the last step.
use content::story::{self, QuestDef, Step, StepDef};
use content::Race;

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct QuestState {
    pub quest: u16,
    pub step: u8,
    pub progress: u32,
    pub ready: bool,
    /// Tick at which a timed `Run` step started (first waypoint touched); 0 when not running.
    pub t0: u64,
}

#[derive(Debug, Clone, PartialEq, Eq)]
pub enum Event {
    /// The quest log entry changed. `echo` is a story beat to show when a step completed ("" if none).
    Changed { quest: u16, echo: &'static str },
    /// A timed run ran out: progress went back to zero.
    Reset { quest: u16 },
    /// A quest drop was rolled for this player.
    Item { item: u32 },
}

pub fn begin(def: &QuestDef) -> QuestState {
    QuestState {
        quest: def.id,
        step: 0,
        progress: 0,
        ready: false,
        t0: 0,
    }
}

pub fn def_of(q: &QuestState) -> Option<&'static QuestDef> {
    story::quest(q.quest)
}

pub fn current(q: &QuestState) -> Option<&'static StepDef> {
    def_of(q)?.steps.get(q.step as usize)
}

/// The next playable quest this NPC can offer to this race, ignoring the level gate
/// (the caller decides what to say when the player is too low).
pub fn next_offer(
    race: Race,
    npc: u16,
    done: &[u16],
    active: &[QuestState],
) -> Option<&'static QuestDef> {
    story::QUESTS.iter().find(|q| {
        q.race == race
            && q.giver == npc
            && story::playable(q)
            && !done.contains(&q.id)
            && !active.iter().any(|a| a.quest == q.id)
            && (q.order == 1
                || story::QUESTS
                    .iter()
                    .any(|p| p.race == race && p.order + 1 == q.order && done.contains(&p.id)))
    })
}

/// The specialist trial this NPC can offer: job tier 2 opens the Lv30 vocation trial, tier 3 the
/// Lv40 mastery trial. The level gate is the caller's business, exactly as it is for the chapter
/// quests, so that a too-low player is offered the trial and told why it waits.
pub fn trial_offer(
    class: u16,
    job_tier: u8,
    npc: u16,
    done: &[u16],
    active: &[QuestState],
) -> Option<&'static QuestDef> {
    let def = story::trial_for(class, job_tier.checked_sub(1)?)?;
    let ok = def.giver == npc
        && !done.contains(&def.id)
        && !active.iter().any(|a| a.quest == def.id);
    ok.then_some(def)
}

fn advance(q: &mut QuestState, out: &mut Vec<Event>) {
    let Some(def) = def_of(q) else { return };
    let Some(step) = current(q) else { return };
    if q.progress < step.step.goal() {
        out.push(Event::Changed {
            quest: q.quest,
            echo: "",
        });
        return;
    }
    let echo = step.done;
    if (q.step as usize) + 1 < def.steps.len() {
        q.step += 1;
        q.progress = 0;
    } else {
        q.ready = true;
    }
    out.push(Event::Changed {
        quest: q.quest,
        echo,
    });
}

/// O(Q) in active quests (tiny). `roll` yields a number in 0..100 for drop chances.
pub fn on_kill(
    quests: &mut [QuestState],
    mob: u16,
    roll: &mut dyn FnMut() -> u32,
    out: &mut Vec<Event>,
) {
    for q in quests.iter_mut().filter(|q| !q.ready) {
        let Some(step) = current(q) else { continue };
        match step.step {
            Step::Kill { mob: m, .. } if m == mob => {
                q.progress += 1;
                advance(q, out);
            }
            Step::Collect {
                mob: m,
                item,
                chance_pct,
                ..
            } if m == mob => {
                if roll() < chance_pct {
                    q.progress += 1;
                    out.push(Event::Item { item });
                    advance(q, out);
                }
            }
            _ => {}
        }
    }
}

/// A successful cast counts toward a trial step that asks for that skill. The server checks `landed`
/// before calling this, so a refused cast (range, cooldown, resource) never advances the trial.
pub fn on_cast(quests: &mut [QuestState], skill: u16, out: &mut Vec<Event>) {
    for q in quests.iter_mut().filter(|q| !q.ready) {
        if matches!(current(q).map(|s| s.step), Some(Step::Cast { skill: s, .. }) if s == skill) {
            q.progress += 1;
            advance(q, out);
        }
    }
}

pub fn wants_channel(quests: &[QuestState], node: u16) -> Option<u32> {
    quests
        .iter()
        .filter(|q| !q.ready)
        .find_map(|q| match current(q)?.step {
            Step::Channel { node: n, secs } if n == node => Some(secs),
            _ => None,
        })
}

pub fn on_channel(quests: &mut [QuestState], node: u16, out: &mut Vec<Event>) {
    for q in quests.iter_mut().filter(|q| !q.ready) {
        if matches!(current(q).map(|s| s.step), Some(Step::Channel { node: n, .. }) if n == node) {
            q.progress = 1;
            advance(q, out);
        }
    }
}

pub fn on_position(quests: &mut [QuestState], x: f32, y: f32, tick: u64, out: &mut Vec<Event>) {
    for q in quests.iter_mut().filter(|q| !q.ready) {
        match current(q).map(|s| s.step) {
            Some(Step::Reach {
                x: rx,
                y: ry,
                radius,
            }) => {
                if (rx - x).powi(2) + (ry - y).powi(2) <= radius * radius {
                    q.progress = 1;
                    advance(q, out);
                }
            }
            Some(Step::Run { points, secs }) => {
                // Timed out: back to the start without penalty.
                if q.progress > 0 && tick > q.t0 + secs as u64 * content::TICK_HZ {
                    q.progress = 0;
                    q.t0 = 0;
                    out.push(Event::Reset { quest: q.quest });
                }
                if let Some(&(px, py, pr)) = points.get(q.progress as usize) {
                    if (px - x).powi(2) + (py - y).powi(2) <= pr * pr {
                        if q.progress == 0 {
                            q.t0 = tick;
                        }
                        q.progress += 1;
                        advance(q, out);
                    }
                }
            }
            _ => {}
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn q1001() -> QuestState {
        begin(story::quest(1001).unwrap())
    }

    #[test]
    fn kill_steps_count_and_become_ready() {
        let mut qs = [q1001()];
        let mut ev = Vec::new();
        let mut roll = || 0;
        for _ in 0..4 {
            on_kill(&mut qs, content::MOB_LAGOON_SKITTER, &mut roll, &mut ev);
        }
        assert!(!qs[0].ready && qs[0].progress == 4);
        on_kill(&mut qs, content::MOB_LAGOON_SKITTER, &mut roll, &mut ev);
        assert!(qs[0].ready);
        on_kill(&mut qs, content::MOB_LAGOON_SKITTER, &mut roll, &mut ev); // extra kills do nothing once ready
        assert_eq!(qs[0].progress, 5);
    }

    #[test]
    fn wrong_mob_does_not_count() {
        let mut qs = [q1001()];
        let mut ev = Vec::new();
        on_kill(&mut qs, content::MOB_ARCA_KARAT, &mut || 0, &mut ev);
        assert_eq!(qs[0].progress, 0);
        assert!(ev.is_empty());
    }

    #[test]
    fn drops_respect_the_roll_and_cap() {
        let mut qs = [begin(story::quest(1003).unwrap())];
        let mut ev = Vec::new();
        on_kill(&mut qs, content::MOB_ARCA_KARAT, &mut || 99, &mut ev); // roll misses the 25%
        assert_eq!(qs[0].progress, 0);
        for _ in 0..5 {
            on_kill(&mut qs, content::MOB_ARCA_KARAT, &mut || 0, &mut ev);
        }
        assert!(
            qs[0].ready && qs[0].progress == 3,
            "stops at 3 shards: {:?}",
            qs[0]
        );
        assert_eq!(
            ev.iter()
                .filter(|e| matches!(e, Event::Item { .. }))
                .count(),
            3
        );
    }

    #[test]
    fn multi_step_quest_moves_to_next_step() {
        let mut qs = [begin(story::quest(1005).unwrap())];
        let mut ev = Vec::new();
        for _ in 0..8 {
            on_kill(&mut qs, content::MOB_PEMBELOT, &mut || 0, &mut ev);
        }
        assert_eq!((qs[0].step, qs[0].progress, qs[0].ready), (1, 0, false));
        on_kill(&mut qs, content::MOB_JURU_UKUR, &mut || 0, &mut ev);
        assert!(qs[0].ready);
    }

    #[test]
    fn channel_and_reach_complete_their_steps() {
        let mut qs = [
            begin(story::quest(1002).unwrap()),
            begin(story::quest(1004).unwrap()),
        ];
        let mut ev = Vec::new();
        assert_eq!(wants_channel(&qs, story::NODE_WEEPING_CORE), Some(10));
        on_channel(&mut qs, story::NODE_WEEPING_CORE, &mut ev);
        on_position(&mut qs, 0.0, 0.0, 0, &mut ev);
        assert!(qs[0].ready && !qs[1].ready);
        on_position(&mut qs, 78.0, -60.0, 0, &mut ev);
        assert!(qs[1].ready);
        assert!(ev
            .iter()
            .any(|e| matches!(e, Event::Changed { echo, .. } if !echo.is_empty())));
    }

    #[test]
    fn timed_run_needs_waypoints_in_order_and_resets_on_timeout() {
        let def = story::quest(2002).unwrap();
        let Step::Run { points, secs } = def.steps[0].step else {
            panic!("2002 is a run")
        };
        let mut qs = [begin(def)];
        let mut ev = Vec::new();
        // Skipping ahead to waypoint 2 does nothing.
        on_position(&mut qs, points[1].0, points[1].1, 10, &mut ev);
        assert_eq!(qs[0].progress, 0);
        on_position(&mut qs, points[0].0, points[0].1, 10, &mut ev);
        assert_eq!((qs[0].progress, qs[0].t0), (1, 10));
        // Too slow: the second banner after the deadline resets the run.
        let late = 10 + secs as u64 * content::TICK_HZ + 1;
        on_position(&mut qs, points[1].0, points[1].1, late, &mut ev);
        assert_eq!(qs[0].progress, 0, "timed out");
        assert!(ev.iter().any(|e| matches!(e, Event::Reset { .. })));
        // A clean run completes.
        for (i, p) in points.iter().enumerate() {
            on_position(&mut qs, p.0, p.1, 1000 + i as u64 * 20, &mut ev);
        }
        assert!(qs[0].ready);
    }

    #[test]
    fn offers_follow_the_line_in_order() {
        let race = Race::Atlantean;
        assert_eq!(
            next_offer(race, story::NPC_ADHISTI, &[], &[]).unwrap().id,
            1001
        );
        assert!(
            next_offer(race, story::NPC_MAHES, &[], &[]).is_none(),
            "quest 2 is locked until 1 is done"
        );
        assert_eq!(
            next_offer(race, story::NPC_MAHES, &[1001], &[]).unwrap().id,
            1002
        );
        assert!(next_offer(
            race,
            story::NPC_MAHES,
            &[1001],
            &[begin(story::quest(1002).unwrap())]
        )
        .is_none());
    }
}
