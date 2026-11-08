//! The model provider behind NPC speech.
//!
//! `World::ask` has already checked that the player is alive, near the NPC, inside the zone and inside the
//! one-second speak allowance before it calls [`submit`]. This module then runs the provider call on a Tokio
//! task, so the 10 Hz world tick never waits on the network; the answer comes back through [`start`]'s channel
//! and is pushed as an ordinary `ServerMsg::Speech` by `main`.
//!
//! Every failure (no configuration, timeout, HTTP error, an empty or unusable answer) falls back to
//! [`crate::speech::reply`], the deterministic in-character line, so an NPC always answers.
//!
//! Configuration is environment only, never committed:
//! `LEMURIAN_LLM_URL` (required, an OpenAI-compatible chat-completions endpoint), `LEMURIAN_LLM_MODEL`
//! (required), `LEMURIAN_LLM_KEY` (optional; omitted for a local server such as Ollama), and
//! `LEMURIAN_LLM_TIMEOUT` (seconds, default 12, clamped 2-30).

use crate::speech::{self, Reply};
use std::net::SocketAddr;
use std::sync::OnceLock;
use std::time::Duration;
use tokio::sync::mpsc::{unbounded_channel, UnboundedReceiver, UnboundedSender};

/// One question, already validated by the world, waiting for a model answer.
pub struct Request {
    pub addr: SocketAddr,
    pub npc: u32,
    pub speaker: String,
    pub persona: String,
    pub question: String,
    /// Sent when the provider fails, so silence is never the answer.
    pub fallback: Reply,
}

/// One answer, ready to be pushed to that player's outbox.
pub struct Answer {
    pub addr: SocketAddr,
    pub npc: u32,
    pub speaker: String,
    pub reply: Reply,
}

static REQUESTS: OnceLock<UnboundedSender<Request>> = OnceLock::new();

/// True when a provider is configured. The world still calls the fallback immediately otherwise, which keeps
/// unit tests and offline play fully synchronous.
pub fn enabled() -> bool {
    REQUESTS.get().is_some()
}

/// Hand a question to the provider task. False means no provider is running (the caller uses the fallback).
pub fn submit(req: Request) -> bool {
    match REQUESTS.get() {
        Some(tx) => tx.send(req).is_ok(),
        None => false,
    }
}

#[derive(Clone)]
struct Config {
    url: String,
    model: String,
    key: String,
    timeout: Duration,
}

impl Config {
    fn from_env() -> Option<Config> {
        let url = std::env::var("LEMURIAN_LLM_URL").ok().filter(|s| !s.trim().is_empty())?;
        let model = std::env::var("LEMURIAN_LLM_MODEL").ok().filter(|s| !s.trim().is_empty())?;
        let key = std::env::var("LEMURIAN_LLM_KEY").unwrap_or_default();
        let timeout = std::env::var("LEMURIAN_LLM_TIMEOUT")
            .ok()
            .and_then(|v| v.parse::<u64>().ok())
            .map(|s| Duration::from_secs(s.clamp(2, 30)))
            .unwrap_or(Duration::from_secs(12));
        Some(Config { url, model, key, timeout })
    }
}

/// Start the provider worker when the environment names one. The receiver yields answers as they arrive; the
/// caller polls it every tick. `None` means speech stays on the deterministic fallback.
pub fn start() -> Option<UnboundedReceiver<Answer>> {
    let cfg = Config::from_env()?;
    let (req_tx, mut req_rx) = unbounded_channel::<Request>();
    let (ans_tx, ans_rx) = unbounded_channel::<Answer>();
    if REQUESTS.set(req_tx).is_err() {
        tracing::warn!("npc speech: provider already started");
        return None;
    }
    tracing::info!("npc speech: model provider configured ({} at {})", cfg.model, cfg.url);
    tokio::spawn(async move {
        let client = match reqwest::Client::builder().timeout(cfg.timeout).build() {
            Ok(c) => c,
            Err(e) => {
                tracing::error!("npc speech: http client failed: {e}");
                return;
            }
        };
        while let Some(req) = req_rx.recv().await {
            let client = client.clone();
            let cfg = cfg.clone();
            let ans_tx = ans_tx.clone();
            // One task per question: a slow answer must not hold up the next player's.
            tokio::spawn(async move {
                let reply = match complete(&client, &cfg, &req.persona, &req.question).await {
                    Some(text) => speech::line(sanitize(&text)),
                    None => req.fallback.clone(),
                };
                let _ = ans_tx.send(Answer { addr: req.addr, npc: req.npc, speaker: req.speaker, reply });
            });
        }
    });
    Some(ans_rx)
}

/// The request body, split out so the shape is unit-tested without a network.
fn body(cfg: &Config, persona: &str, question: &str) -> serde_json::Value {
    serde_json::json!({
        "model": cfg.model,
        "messages": [
            { "role": "system", "content": persona },
            { "role": "user", "content": question },
        ],
        "max_tokens": 160,
        "temperature": 0.7,
        "stream": false,
    })
}

/// OpenAI-compatible chat completion. `None` on any failure, which routes the answer to the fallback.
async fn complete(client: &reqwest::Client, cfg: &Config, persona: &str, question: &str) -> Option<String> {
    let mut req = client.post(&cfg.url).json(&body(cfg, persona, question));
    if !cfg.key.trim().is_empty() {
        req = req.bearer_auth(cfg.key.trim());
    }
    let resp = match req.send().await {
        Ok(r) => r,
        Err(e) => {
            tracing::warn!("npc speech: provider request failed: {e}");
            return None;
        }
    };
    let status = resp.status();
    if !status.is_success() {
        tracing::warn!("npc speech: provider returned {status}");
        return None;
    }
    let v: serde_json::Value = match resp.json().await {
        Ok(v) => v,
        Err(e) => {
            tracing::warn!("npc speech: provider sent unreadable json: {e}");
            return None;
        }
    };
    // Chat-completions shape; a few providers nest the text in an array of parts instead of a plain string.
    let content = &v["choices"][0]["message"]["content"];
    let text = match content.as_str() {
        Some(s) => s.to_string(),
        None => content
            .as_array()?
            .iter()
            .filter_map(|part| part["text"].as_str())
            .collect::<Vec<_>>()
            .join(" "),
    };
    let text = text.trim().to_string();
    if text.is_empty() {
        return None;
    }
    Some(text)
}

/// Model output is untrusted text that goes straight to a client log and a mouth. Drop control characters,
/// flatten line breaks, collapse whitespace and cap at 320 characters on a word boundary; the 12 s `secs` cap
/// already matches a short spoken line.
pub fn sanitize(text: &str) -> String {
    let mut flat = String::with_capacity(text.len());
    for c in text.chars() {
        if c == '\n' || c == '\r' || c == '\t' {
            flat.push(' ');
        } else if !c.is_control() {
            flat.push(c);
        }
    }
    let mut joined = String::with_capacity(flat.len());
    for word in flat.split_whitespace() {
        if !joined.is_empty() {
            joined.push(' ');
        }
        joined.push_str(word);
    }
    if joined.chars().count() <= 320 {
        return joined;
    }
    let mut cut = joined.char_indices().nth(320).map(|(i, _)| i).unwrap_or(joined.len());
    if let Some(space) = joined[..cut].rfind(' ') {
        cut = space;
    }
    let mut out = joined[..cut].trim_end_matches(|c: char| c.is_ascii_punctuation()).to_string();
    out.push_str("...");
    out
}

#[cfg(test)]
mod tests {
    use super::*;

    fn cfg() -> Config {
        Config {
            url: "http://127.0.0.1:11434/v1/chat/completions".into(),
            model: "test-model".into(),
            key: String::new(),
            timeout: Duration::from_secs(3),
        }
    }

    #[test]
    fn body_carries_persona_question_and_model() {
        let b = body(&cfg(), "You are Sarimah, a trader.", "Who are you?");
        assert_eq!(b["model"], "test-model");
        assert_eq!(b["messages"][0]["role"], "system");
        assert_eq!(b["messages"][0]["content"], "You are Sarimah, a trader.");
        assert_eq!(b["messages"][1]["role"], "user");
        assert_eq!(b["messages"][1]["content"], "Who are you?");
        assert_eq!(b["stream"], false);
    }

    #[test]
    fn sanitize_flattens_controls_and_caps_length() {
        assert_eq!(sanitize("  I am\nSarimah,\tthe trader.  "), "I am Sarimah, the trader.");
        let long = "kata ".repeat(200);
        let s = sanitize(&long);
        assert!(s.chars().count() <= 323, "length {}", s.chars().count());
        assert!(s.ends_with("..."));
        assert!(!s.contains('\n'));
        assert!(!sanitize("a\u{0}b").contains('\u{0}'));
    }

    #[test]
    fn submit_without_a_provider_reports_failure() {
        if enabled() {
            return; // a provider was configured for this test run; start() owns the sending side
        }
        let req = Request {
            addr: "127.0.0.1:9999".parse().unwrap(),
            npc: 1,
            speaker: "Nyai Sarimah".into(),
            persona: "You are Sarimah.".into(),
            question: "Hello?".into(),
            fallback: speech::line("Hello, sailor.".into()),
        };
        assert!(!submit(req), "no provider task is running");
    }
}
