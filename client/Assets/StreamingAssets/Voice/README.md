# NPC voice clips

`ServerMsg::Speech.voice` names one file in this folder (with or without an extension; `.wav` is assumed).
The client loads it on demand, caches it for the session, plays it in 3D from the NPC, and moves the NPC's
mouth from the clip's loudness (`Voice.cs`). No clip means the written line still drives the mouth, so speech
never depends on TTS being available.

- Formats: `.wav` (PCM), `.ogg`, `.mp3`, `.aiff`. Mono, 22-44 kHz is enough; keep lines short (<= 12 s, the
  server caps `secs` at 12).
- Naming: a stable key per line, e.g. `sarimah_greeting_1`. The same key must be reused for the same text so
  the clip cache and the server's line hash agree.
- Headless and muted machines report no audio signal; after 1 s of silence `Voice` falls back to a syllable
  rhythm so the face still moves in screenshots and recordings.
- Generated files are not committed to the repository (license and size); they are produced by the TTS step and
  shipped with the build, or downloaded into this folder at startup by a later phase.

Local test (macOS has an Indonesian voice):

```
say -v Damayanti -o /tmp/dev.aiff "Selamat datang di Kemuning, pengembara."
afconvert -f WAVE -d LEI16@22050 -c 1 /tmp/dev.aiff client/Assets/StreamingAssets/Voice/dev.wav
LEMURIAN_TALK=1 LEMURIAN_VOICE=dev tools/gameshot.sh voice 1 "0,0" 10 "180,0,0.75" /tmp/voice
```

The log line `Voice dev at 1s: peak rms ... (audio driven)` confirms the mouth follows the clip; `(silent
device, rhythm fallback)` means the machine has no audio output.
