# NPC speech with an LLM

Status: seam in place (2026-11-03). The server answers free-form NPC questions from an in-character fallback;
the client already animates the NPC's mouth. The model provider and TTS are the next two plugs.

## Goal

Any NPC can hold a short conversation with a player. The model writes only dialogue. It never grants quests,
never mints items, never moves characters: those stay on the structured `Dialogue` / `Accept` / `TurnIn`
messages the server already owns.

## Flow

```
player text
   -> ClientMsg::Ask { seq, npc, text }              (UDP, capped at 120 chars like Chat)
   -> world.ask(): alive, in INTERACT_RANGE, 1 per second, NPC belongs to the zone
   -> speech::persona(npc) + question               (the provider seam)
   -> ServerMsg::Speech { npc, speaker, text, secs, voice }
   -> client: log line; Mouth.Say(text, secs) on the NPC body
   -> (TTS) voice clip plays; Mouth.SpeakLevel(rms) each frame instead of the text schedule
```

`world.ask` also sets `talking = Some(npc_id)`, so a player can ask a question and then Accept/TurnIn as usual.

## Server seam

`server/crates/gameserver/src/speech.rs`

- `persona(&NpcDef) -> String`: name, title, every answer from the NPC's `talk` table with its flag. This is the
  system prompt.
- `reply(&NpcDef, &str) -> Reply { text, secs, voice }`: today a deterministic in-character fallback (greeting,
  self-introduction, or one of its own lines chosen by the question's hash). Replace the body with a provider
  call; keep the signature.
- The world tick must never wait on the network. A provider call belongs on the async runtime; when the answer
  arrives it pushes `ServerMsg::Speech` through the outbox for that player. Until then the fallback answers
  immediately, which keeps the game playable offline.

Configuration, read at startup, never committed:
`LEMURIAN_LLM_URL`, `LEMURIAN_LLM_KEY`, `LEMURIAN_LLM_MODEL`, optional `LEMURIAN_TTS_URL`.

Prompt size stays small: persona + one question. Do not paste the whole quest log; if quest context matters,
include only the NPC's own zone and the quests it gives/turns in.

## Client seam

`client/Assets/Scripts/Game/Mouth.cs` — `Mouth` base: `Say(text, seconds)`, `StopTalk()`, `SpeakLevel(0..1)`.
`Mouth.Of(actor)` finds the driver on any actor.

- `VrmFace.cs` maps speech onto VRM morphs `Fcl_MTH_A/I/U/E/O`. `Say` drives a syllable rhythm from the text;
  `SpeakLevel` follows real audio. It also blinks with `Fcl_EYE_Close_L/R`.
  - `Visemes.cs` cuts the written line into a vowel timeline: each vowel holds one of five shapes, stop
    consonants (m/b/p) close the lips, diphthongs glide, and the shapes cross-fade. The same timeline drives VRM
    and procedural heads, so a written line moves even with no audio.
  - Measured on the shipped VRMs (glTF `targets` parsed directly): `Fcl_MTH_I` moves the lips only 5 mm and
    `Fcl_MTH_U` moves them without parting them, so i/u words read as a closed mouth. `VrmFace` therefore mixes a
    jaw-drop base (`A` at 0.20·I, 0.65·U, 0.15·E) under the vowel shape and trims `O`, which in the source opens
    wider than `A`. Verified with held-shape captures (A tall, E wide, I wide and thin, U small and round, O
    rounded) and with a full spoken line captured frame by frame.
- `JawMouth.cs` does the same on procedural NPC heads: the dark mouth line grows and the lower lip drops.
- `GameBootstrap.SpeakNpc` routes `Speech` and `Dialogue` to the right actor. `Dialogue` lines already animate
  today, so the mouth can be judged before any model is connected.

### TTS and lip sync

The `voice` field in `Speech` is the hand-off point. Three options, in order of effort:

1. **Built-in, no dependency (default)**: `Say(text, secs)` drives the mouth from text timing. Fine for
   subtitled conversation and cheap.
2. **Audio-driven, built in (done, 2026-11-03)**: `client/Assets/Scripts/Game/Voice.cs` loads
   `StreamingAssets/Voice/<voice>`, plays it in 3D from the NPC and calls `mouth.SpeakLevel(rms)` from
   `AudioSource.GetOutputData` every frame; `VrmFace` and `JawMouth` already follow `AudioLevel`, so no mouth
   code changes. Clips are cached per key. A missing file, a failed load or a silent device falls back to the
   text timing (the silent-device case falls back to a syllable rhythm, so headless captures still move).
   Formats: wav/ogg/mp3/aiff. Verified end to end with a locally generated Indonesian `say` clip
   (`Voice dev at 1s: peak rms 0.198 (audio driven)`), see `client/Assets/StreamingAssets/Voice/README.md`.
3. **External viseme libraries**: [uLipSync](https://github.com/hecomi/uLipSync) (MIT, audio → viseme weights,
   the closest drop-in if per-vowel accuracy matters), OVRLipSync (needs the Oculus runtime and a user consent
   flow), SALSA and Rhubarb (text → visemes, paid or heavier). Any of them can feed `SpeakLevel` or write the
   morphs directly; the built-in driver stays the default so the game never depends on a service or a plugin
   to speak.

Voice clips should be cached by line hash on the client; a repeated greeting must not pay for TTS twice.

Phase 3 therefore only needs: the server (or a build step) writing clips and naming them in `Speech.voice`, and
a downloader for one-time clips if they are not shipped.

## Rules and safety

- **No model authority.** Speech is text and a clip. All game state changes stay in typed server handlers.
- **Rate** one question per second per player (reuses the chat allowance), 120 characters, control characters
  stripped by `clean_chat`.
- **Range** `INTERACT_RANGE` and zone membership, checked in `world.ask` before any model call.
- **Budget** cap concurrent provider calls per zone and per account per minute; on timeout, budget exhaustion or
  provider error, send the deterministic fallback line instead of silence.
- **Content** NPCs may discuss the story and themselves. Refusals and out-of-world answers fall back to the
  canonical line. Never let the model ask for personal data or promise gameplay outcomes.

## Phases

1. **Done** — protocol (`Ask` / `Speech`), server range/rate gate, fallback persona, client mouth on VRM and
   procedural heads, golden-byte and unit tests.
2. **Done (2026-11-03)** — `gameserver/src/llm.rs`: `reqwest` worker on the Tokio runtime, `LEMURIAN_LLM_URL`,
   `_MODEL`, `_KEY` (optional bearer), `_TIMEOUT` (2–30 s, default 12). `world.ask` marks the NPC as talking,
   submits, and the tick drains the answer channel into `World::deliver_speech` as `Speech`; one call per player
   in flight (`llm_pending`), timeout/error/empty reply falls back to `speech::reply`. Verified end to end
   against a local fake OpenAI-compatible server: the provider received the persona + question and the client
   logged `SPEECH Nyai Sarimah: … (7.7s)` and moved the NPC's mouth.
3. **TTS** — audio path done (`Voice.cs`, RMS → `SpeakLevel`); still open: clip generation/caching keyed by line
   hash. Optionally uLipSync for audio-analysis visemes.
4. **Content** — per-NPC persona extras (region, current chapter flags) in `content::story` only; no prompts in
   the client.

## Open decisions

- Model provider and language (story text is English; the owner's chat is Indonesian). Keep the NPC's language
  in its persona.
- Whether answers are streamed word by word or sent as one `Speech`. UDP and 1200-byte packets favour one or two
  short sentences; the 12 s `secs` cap matches.
- Whether nearby players see the NPC's reply. Today `Speech` goes only to the asker; zone-wide ambience is a
  later option with the same message.
