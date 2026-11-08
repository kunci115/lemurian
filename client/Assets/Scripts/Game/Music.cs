using UnityEngine;

namespace Lemurian
{
    /// A quiet gamelan bed, synthesized at startup like every other sound in the game: a slendro-like
    /// pentatonic saron over a slow gong and a low drone. Twenty-four seconds, written to loop: a note that
    /// rings past the end wraps its tail into the start, so the join is inaudible.
    /// Under it sits a second, faster layer (drums and a minor-pentatonic ostinato) that stays silent until a
    /// blow lands and fades out again a few seconds after the last one, so a fight is audible before the
    /// damage numbers are read.
    public sealed class Music : MonoBehaviour
    {
        const int Rate = 44100;
        const float LoopSeconds = 24f;
        const float WarSeconds = 8f;

        static readonly float[] Scale = { 293.66f, 329.63f, 392.00f, 440.00f, 493.88f }; // D E G A B
        static readonly float[] WarScale = { 293.66f, 349.23f, 392.00f, 440.00f, 523.25f }; // D F G A C: the minor
        static readonly int[] Motif =
        {
             0, -1,  2,  3, -1,  2,  4,  3,  1, -1,  2,  0,
             3,  4, -1,  2,  4,  3,  2, -1,  1,  0, -1, -1
        };
        // Sixteen half-second beats. A drum on most of them, the ostinato only where the motif has air.
        static readonly int[] WarBeat = { 0, 0, -1, 1, 0, 0, 2, -1, 0, 1, 0, 2, 0, -1, 1, 0 };
        static readonly int[] WarNote = { 0, -1, 2, -1, 1, -1, 3, 2, -1, 4, -1, 1, 0, 2, -1, 3 };

        AudioSource _src, _war;
        float _warT;

        public static Music Create()
        {
            var g = new GameObject("Music");
            var m = g.AddComponent<Music>();
            m.Init();
            return m;
        }

        /// Holds the war layer up for eight seconds; every blow refreshes it.
        public void Tense()
        {
            _warT = 8f;
        }

        void Init()
        {
            _src = gameObject.AddComponent<AudioSource>();
            _src.clip = Build();
            _src.loop = true;
            _src.volume = 0.42f;
            _src.spatialBlend = 0f;
            _src.playOnAwake = false;
            _src.Play();

            _war = gameObject.AddComponent<AudioSource>();
            _war.clip = BuildWar();
            _war.loop = true;
            _war.volume = 0f;
            _war.spatialBlend = 0f;
            _war.playOnAwake = false;
            _war.Play();
        }

        void Update()
        {
            if (_war == null) return;
            if (_warT > 0f) _warT -= Time.deltaTime;
            // Slow both ways: the drums rise into a fight and only let go once the last blow has faded.
            float target = _warT > 0f ? 0.34f : 0f;
            _war.volume = Mathf.MoveTowards(_war.volume, target, Time.deltaTime * 0.22f);
        }

        AudioClip BuildWar()
        {
            int n = Mathf.RoundToInt(Rate * WarSeconds);
            var buf = new float[n];
            // A low fifth drone with a slight beat, quieter than the bed.
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                buf[i] += Mathf.Sin(2f * Mathf.PI * (735f / WarSeconds) * t) * 0.024f;
                buf[i] += Mathf.Sin(2f * Mathf.PI * (738f / WarSeconds) * t) * 0.018f;
            }
            for (int beat = 0; beat < WarBeat.Length; beat++)
            {
                float at = beat * 0.5f;
                if (WarBeat[beat] >= 0) Drum(buf, at, WarBeat[beat] == 2 ? 0.9f : 0.7f);
                int k = WarNote[beat];
                if (k >= 0) Note(buf, at, 0.9f, WarScale[k], 0.030f, 5.5f);
            }
            // The downbeat of the phrase: one harder stroke, so the loop has a pulse instead of a treadmill.
            Drum(buf, 0f, 1f);
            var clip = AudioClip.Create("war", n, 1, Rate, false);
            clip.SetData(buf, 0);
            return clip;
        }

        /// A frame drum: a pitch-dropping body tone plus a short noise skin slap.
        static void Drum(float[] buf, float start, float amp)
        {
            int n = buf.Length;
            int s0 = Mathf.RoundToInt(start * Rate);
            int len = Mathf.RoundToInt(0.42f * Rate);
            var rng = new System.Random(Mathf.RoundToInt(start * 1000f) + 17);
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Clamp01(t / 0.002f) * Mathf.Exp(-t * 13f);
                float f = Mathf.Lerp(118f, 52f, Mathf.Clamp01(t / 0.16f));
                float v = Mathf.Sin(2f * Mathf.PI * f * t) * 0.85f;
                v += ((float)rng.NextDouble() * 2f - 1f) * 0.5f * Mathf.Exp(-t * 60f);
                buf[(s0 + i) % n] += v * amp * env * 0.16f;
            }
        }

        AudioClip Build()
        {
            int n = Mathf.RoundToInt(Rate * LoopSeconds);
            var buf = new float[n];
            // Drone: two low sines beating gently under everything.
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float swell = 0.55f + 0.45f * Mathf.Sin(2f * Mathf.PI * t / LoopSeconds);
                // Whole cycles in 24 s (1762 and 1774), so the drone meets itself exactly at the loop joint.
                buf[i] += Mathf.Sin(2f * Mathf.PI * (1762f / LoopSeconds) * t) * 0.030f * swell;
                buf[i] += Mathf.Sin(2f * Mathf.PI * (1774f / LoopSeconds) * t) * 0.022f * swell;   // slow beat against the first
            }
            // Gong at the head of the loop and the midpoint, the colotomic skeleton of the piece.
            Note(buf, 0.0f, 9f, 73.42f, 0.085f, 0.55f);
            Note(buf, 12.0f, 8f, 98.00f, 0.055f, 0.62f);
            // Saron melody, one beat per motif entry. Rests keep it sparse; the scale is chosen to sit well
            // over the drone without ever resolving hard, which is what makes a loop tolerable.
            for (int beat = 0; beat < Motif.Length; beat++)
            {
                int k = Motif[beat];
                if (k < 0) continue;
                float detune = 1f + ((beat * 37) % 11 - 5) * 0.0016f;   // a hand-hammered note is never dead on
                Note(buf, beat * 1.0f, 2.6f, Scale[k] * detune, 0.052f, 2.6f);
                // Every fourth struck note also rings an octave above, faint, like a saron's shimmer.
                if (beat % 4 == 0) Note(buf, beat * 1.0f + 0.01f, 1.6f, Scale[k] * 2f * detune, 0.013f, 3.4f);
            }
            // A kempul (hanging gong) answers the melody now and then.
            Note(buf, 6.0f, 5f, 146.83f, 0.040f, 1.1f);
            Note(buf, 18.0f, 5f, 130.81f, 0.038f, 1.1f);
            var clip = AudioClip.Create("gamelan", n, 1, Rate, false);
            clip.SetData(buf, 0);
            return clip;
        }

        /// Adds one struck note, with an inharmonic metallophone spectrum (2.76x and 5.40x are what makes a
        /// bronze bar sound like bronze rather than a violin), wrapping the tail into the loop start.
        static void Note(float[] buf, float start, float dur, float freq, float amp, float decay)
        {
            int n = buf.Length;
            int s0 = Mathf.RoundToInt(start * Rate);
            int len = Mathf.RoundToInt(dur * Rate);
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Clamp01(t / 0.004f) * Mathf.Exp(-t * decay);
                float v = Mathf.Sin(2f * Mathf.PI * freq * t)
                        + 0.34f * Mathf.Sin(2f * Mathf.PI * freq * 2.76f * t) * Mathf.Exp(-t * decay * 1.8f)
                        + 0.11f * Mathf.Sin(2f * Mathf.PI * freq * 5.40f * t) * Mathf.Exp(-t * decay * 3.2f);
                buf[(s0 + i) % n] += v * amp * env;
            }
        }
    }
}
