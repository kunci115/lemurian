//! NPC speech: the seam between the authoritative world and a language model.
//!
//! The world calls [`reply`] only after it has checked that the player is alive, in range of the NPC and inside
//! the one-second speak allowance. This module never touches game state: an answer is text (and, later, a voice
//! clip), so a model can never mint items, complete quests or move a character. Quest actions stay on the
//! structured `Dialogue` message.
//!
//! To plug in a model, replace the body of [`reply`] with a provider call and keep this signature. The server is
//! synchronous per tick, so the call must run on the async runtime (a task that pushes `ServerMsg::Speech`
//! through the outbox when the answer arrives), never block the tick. Configuration belongs in environment
//! variables read at startup (`LEMURIAN_LLM_URL`, `LEMURIAN_LLM_KEY`, `LEMURIAN_LLM_MODEL`), never in the repo.

use content::story;

#[derive(Clone)]
pub struct Reply {
    pub text: String,
    /// How long the line takes to say. The client drives the NPC's mouth from this when it has no audio.
    pub secs: f32,
    /// Optional TTS clip URL or asset key; empty means text only.
    pub voice: String,
}

/// Lines the model should be given as context, in order: who the NPC is, where they stand, and what they say
/// by default. A provider sends this as the system prompt plus the player's question.
pub fn persona(npc: &story::NpcDef) -> String {
    let mut s = format!(
        "You are {}, {}. Speak in character, briefly (one or two sentences), and never invent quests, items or \
         places that are not in your lines. The player is a sailor of the Kemuning coast.\n",
        npc.name, npc.title
    );
    for (flag, lines) in npc.talk {
        let when = if flag.is_empty() { "always" } else { flag };
        s.push_str(&format!("[{}] {}\n", when, lines.join(" ")));
    }
    s
}

/// Answer one question in the NPC's voice.
///
/// Until a provider is configured this is a deterministic, in-character fallback: it greets, introduces the
/// speaker, or returns one of the NPC's own lines chosen by the question's hash, so repeated questions give
/// repeatable answers and nothing off-theme is made up.
pub fn reply(npc: &story::NpcDef, question: &str) -> Reply {
    let q = question.to_ascii_lowercase();
    let base: &[&str] = npc
        .talk
        .iter()
        .find(|(f, _)| f.is_empty())
        .map(|(_, l)| *l)
        .unwrap_or(&["..."]);
    let text = if q.contains("name") || q.contains("who are you") || q.contains("nama") || q.contains("siapa") {
        format!("I am {}, {}.", npc.name, npc.title)
    } else if q.contains("hello") || q.contains("hi ") || q == "hi" || q.contains("halo") || q.contains("greet") {
        format!("{}: {}", npc.name, base[0])
    } else {
        let i = question
            .bytes()
            .fold(0u32, |a, b| a.wrapping_mul(33).wrapping_add(b as u32)) as usize
            % base.len();
        base[i].to_string()
    };
    line(text)
}

pub fn line(text: String) -> Reply {
    let words = text.split_whitespace().count().max(3);
    Reply {
        secs: (0.7 + words as f32 * 0.32).clamp(1.2, 12.0),
        text,
        voice: String::new(),
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn fallback_is_in_character_and_bounded() {
        let npc = story::npc(story::NPC_KEMALA).unwrap();
        let r = reply(npc, "Who are you?");
        assert!(r.text.contains(npc.name));
        assert!(r.text.contains(npc.title));
        assert!(r.secs >= 1.2 && r.secs <= 12.0);
        assert!(r.voice.is_empty());
    }

    #[test]
    fn fallback_is_deterministic() {
        let npc = story::npc(story::NPC_KEMALA).unwrap();
        assert_eq!(reply(npc, "Tell me about the sea").text, reply(npc, "Tell me about the sea").text);
    }

    #[test]
    fn persona_carries_the_npc_lines() {
        let npc = story::npc(story::NPC_KEMALA).unwrap();
        let p = persona(npc);
        assert!(p.contains(npc.name));
        assert!(p.contains(npc.talk[0].1[0]));
    }
}
