# Lemurian

An open-source 3D MMORPG vertical slice. Unity 6 client, Rust authoritative server, procedural art, and NPCs that talk through an LLM.

Everything in the world is built at runtime: terrain, towns, armour, weapons, plants and animations are code, not imported art. Characters are procedural bodies (an optional VRM avatar path exists for local use). NPC dialogue answers through any OpenAI-compatible endpoint and falls back to an in-character offline reply, so the game speaks even with no service.

- `docs/lore/` world bible
- `docs/story/` chapters, slice design
- `docs/design-brief.md` systems (war, economy, anti-cheat)
- `docs/diagrams/` architecture + story pipeline (archify HTML)
- `server/` Rust workspace: `protocol`, `gameserver`, `botclient`, `ledger`

## Run the server slice
    cd server
    cargo test
    cargo run -p gameserver          # UDP 127.0.0.1:7777
    cargo run -p botclient           # walks to a mob and kills it

Rule: the client sends intent only. The server owns position, range, cooldowns, damage and items.

## Play now
1. `cd server && cargo build --release`
2. Build the player (see `client/README.md`) or open `client/` in Unity 6 and press Play on `Assets/Scenes/Main.unity`.
3. The client starts the server itself. Talk to Dyah Adhisti at the Drowned Gate to begin "The Lattice We Built".

Playable now: Atlantean Lattice Gunner, zone Kemuning Reach, six quests (kill, drop, channel, reach, elite, boss).
Designed next: Garudhar line, specialist jobs at level 30/40 (`docs/design/specialist-jobs.md`).

## NPC conversation
Talk to an NPC with Enter. With `LEMURIAN_LLM_URL` and `LEMURIAN_LLM_MODEL` set, the server asks any OpenAI-compatible chat endpoint in character; otherwise a deterministic local reply is used. Voice clips under `client/Assets/StreamingAssets/Voice/` drive lip sync when present.

## License
MIT, see `LICENSE`. Textures are CC0 (Poly Haven), fonts are OFL; the character avatars used for local development are VRoid Studio exports under their own license and are not distributed here — the client falls back to its procedural bodies. Full attribution: `CREDITS.md`.

Gear and attire are grounded in sourced research: `docs/design/attire-research.md`. Equipment design: `docs/design/equipment.md`.
