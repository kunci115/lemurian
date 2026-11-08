using System.Collections.Generic;
using UnityEngine;

namespace Lemurian
{
    /// The VRM face's talking mouth. VRoid ships 57 facial morphs; the five vowel shapes are enough for a
    /// readable lip sync, and the blink shapes let an NPC look alive while it waits for a reply.
    ///
    /// The written line is cut into syllables by Visemes: every vowel holds its own mouth shape (A, I, U, E, O),
    /// stop consonants close the lips, and the shapes cross-fade instead of snapping. With a TTS clip the same
    /// timeline plays, but the clip's loudness sets how far the lips part, so the face follows the real voice.
    /// This mirrors what the open-source analysers do (uLipSync compares MFCCs against vowel profiles and blends
    /// the matching shapes); the text carries the vowel, the audio carries the energy.
    public sealed class VrmFace : Mouth
    {
        sealed class Face
        {
            public SkinnedMeshRenderer Smr;
            public int Close = -1, A = -1, I = -1, U = -1, E = -1, O = -1, BlinkL = -1, BlinkR = -1;
        }

        static readonly string[] VowelNames = { "Fcl_MTH_A", "Fcl_MTH_I", "Fcl_MTH_U", "Fcl_MTH_E", "Fcl_MTH_O" };

        readonly List<Face> _faces = new List<Face>();
        readonly float[] _w = new float[5];
        List<Visemes.Segment> _segs;
        float _phase, _blinkAt = 2.5f, _blink, _dbg;

        public static VrmFace Attach(GameObject root)
        {
            var v = root.GetComponent<VrmFace>();
            if (v == null) v = root.AddComponent<VrmFace>();
            v.Bind(root.transform);
            return v;
        }

        void Bind(Transform root)
        {
            _faces.Clear();
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var m = smr.sharedMesh;
                if (m == null || m.blendShapeCount == 0) continue;
                int a = m.GetBlendShapeIndex(VowelNames[0]);
                if (a < 0) continue;                       // not a face mesh
                _faces.Add(new Face
                {
                    Smr = smr,
                    Close = m.GetBlendShapeIndex("Fcl_MTH_Close"),
                    A = a,
                    I = m.GetBlendShapeIndex(VowelNames[1]),
                    U = m.GetBlendShapeIndex(VowelNames[2]),
                    E = m.GetBlendShapeIndex(VowelNames[3]),
                    O = m.GetBlendShapeIndex(VowelNames[4]),
                    BlinkL = m.GetBlendShapeIndex("Fcl_EYE_Close_L"),
                    BlinkR = m.GetBlendShapeIndex("Fcl_EYE_Close_R"),
                });
            }
        }

        protected override void OnSay()
        {
            _phase = Random.value * 6.28f;
            _blinkAt = Mathf.Min(_blinkAt, 0.6f);
            _segs = Visemes.Build(Line, Duration);
        }

        void Update()
        {
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Tick(dt);
            if (_faces.Count == 0) return;

            if (System.Environment.GetEnvironmentVariable("LEMURIAN_TALK") != null && !Speaking)
            {
                // dev: photo the mouth. LEMURIAN_VOICE names a StreamingAssets/Voice clip to drive it from audio,
                // LEMURIAN_VISEME=A|I|U|E|O holds one shape for a still.
                var clip = System.Environment.GetEnvironmentVariable("LEMURIAN_VOICE");
                var held = System.Environment.GetEnvironmentVariable("LEMURIAN_VISEME");
                if (string.IsNullOrEmpty(held) && (string.IsNullOrEmpty(clip) || !Voice.Play(this, clip)))
                    Say("Halo, namaku penjaga gerbang. Selamat datang di Kemuning.", 5f);
            }

            var shape = Shape();
            for (int i = 0; i < _w.Length; i++)
            {
                float target = shape.Vowel == i ? Mathf.Clamp01(shape.Open) : 0f;
                _w[i] = Mathf.Lerp(_w[i], target, 1f - Mathf.Exp(-dt * 22f));
            }

            _blinkAt -= dt;
            if (_blinkAt <= 0f) { _blink = 1f; _blinkAt = Random.Range(2.2f, 5.5f); }
            _blink = Mathf.Max(0f, _blink - dt * 8f);

            // This VRM's I and U morphs only pull the lips flat: they barely part them, so a word of i/u reads as a
            // closed mouth. Mix a little of the jaw-drop A shape under them, the way viseme sets in games blend a base
            // openness with the vowel's own mouth corners. O is also taller than A in the source, so it is trimmed.
            float jaw = JawWeight(_w[Visemes.A], _w[Visemes.I], _w[Visemes.U], _w[Visemes.E]);
            if (System.Environment.GetEnvironmentVariable("LEMURIAN_MOUTHDBG") != null && Time.realtimeSinceStartup - _dbg > 1f)
            { _dbg = Time.realtimeSinceStartup; Debug.Log("MOUTH a=" + _w[0].ToString("0.00") + " i=" + _w[1].ToString("0.00") + " u=" + _w[2].ToString("0.00") + " e=" + _w[3].ToString("0.00") + " o=" + _w[4].ToString("0.00") + " jaw=" + jaw.ToString("0.00") + " faces=" + _faces.Count + " A=" + (_faces.Count > 0 ? _faces[0].A : -99) + " U=" + (_faces.Count > 0 ? _faces[0].U : -99)); }
            for (int i = 0; i < _faces.Count; i++)
            {
                var f = _faces[i];
                if (f.Smr == null) continue;
                Set(f.Smr, f.A, jaw);
                Set(f.Smr, f.I, _w[Visemes.I]);
                Set(f.Smr, f.U, _w[Visemes.U] * 0.55f);
                Set(f.Smr, f.E, _w[Visemes.E]);
                Set(f.Smr, f.O, _w[Visemes.O] * 0.80f);
                if (f.BlinkL >= 0) Set(f.Smr, f.BlinkL, _blink);
                if (f.BlinkR >= 0) Set(f.Smr, f.BlinkR, _blink);
            }
        }

        /// How far the jaw drops (the A morph's weight) for the current vowel weights. I and U are mostly lip
        /// shapes in this VRM and barely part the lips, so they borrow some of A's drop; E already opens.
        public static float JawWeight(float a, float i, float u, float e)
        {
            return Mathf.Clamp01(a + 0.20f * i + 0.65f * u + 0.15f * e);
        }

        /// The mouth shape now: spoken syllables from the timeline, energy from the voice clip when there is one.
        Visemes.Shape Shape()
        {
            var held = System.Environment.GetEnvironmentVariable("LEMURIAN_VISEME");
            if (!string.IsNullOrEmpty(held))
            {
                int v = Visemes.VowelOf(char.ToLowerInvariant(held[0]));
                if (v >= 0) return new Visemes.Shape { Vowel = v, Open = 1f };
            }
            if (!Speaking) return new Visemes.Shape { Vowel = -1, Open = 0f };
            if (_segs == null || _segs.Count == 0) _segs = Visemes.Build(Line, Duration);
            var s = Visemes.Sample(_segs, Elapsed);
            // A clip's loudness sets the opening (never zero mid-word, or the jaw would stutter); without a clip a
            // small flutter stands in for the breath behind the syllables.
            s.Open *= AudioLevel >= 0f
                ? Mathf.Clamp01(0.2f + AudioLevel * 3.2f)
                : 0.85f + 0.15f * Mathf.Abs(Mathf.Sin(Elapsed * 13f + _phase));
            return s;
        }

        static void Set(SkinnedMeshRenderer r, int index, float w)
        {
            if (index >= 0) r.SetBlendShapeWeight(index, Mathf.Clamp01(w) * 100f);
        }
    }
}
