using System.Collections.Generic;
using UnityEngine;

namespace Lemurian
{
    /// The procedural head's talking jaw: the dark mouth line changes shape per vowel (A opens tall, I spreads
    /// wide and flat, U and O pucker narrow and round, E sits between) and the lower lip drops with it. The same
    /// Visemes timeline that drives a VRM face drives this, so an NPC built from primitives speaks in step.
    public sealed class JawMouth : Mouth
    {
        public new Transform Line, Lip;   // hides Mouth.Line (the text), which stays as base.Line
        Vector3 _lineScale, _lipPos;
        bool _ready;
        float _w, _x = 1f, _y = 1f;
        int _vowel = -1;
        List<Visemes.Segment> _segs;

        void Awake() { if (Line != null) Cache(); }

        void Cache()
        {
            if (Line != null) _lineScale = Line.localScale;
            if (Lip != null) _lipPos = Lip.localPosition;
            _ready = true;
        }

        protected override void OnSay() { _segs = Visemes.Build(base.Line, Duration); }

        void Update()
        {
            if (!_ready && Line != null) Cache();
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Tick(dt);
            if (System.Environment.GetEnvironmentVariable("LEMURIAN_TALK") != null && !Speaking)
            {
                var clip = System.Environment.GetEnvironmentVariable("LEMURIAN_VOICE");
                var held = System.Environment.GetEnvironmentVariable("LEMURIAN_VISEME");
                if (string.IsNullOrEmpty(held) && (string.IsNullOrEmpty(clip) || !Voice.Play(this, clip)))
                    Say("Halo, selamat datang di Kemuning.", 5f);   // dev: photo a procedural NPC talking
            }

            var shape = Shape();
            if (shape.Vowel >= 0) _vowel = shape.Vowel;
            _w = Mathf.Lerp(_w, Mathf.Clamp01(shape.Open), 1f - Mathf.Exp(-dt * 20f));

            // Target width/height multipliers per vowel; the openness scales the change so a closed stop rests.
            float tx = 1f, ty = 1f;
            switch (_vowel)
            {
                case Visemes.A: tx = 1.10f; ty = 6.2f; break;   // jaw drops: tall opening
                case Visemes.I: tx = 1.50f; ty = 2.2f; break;   // lips spread: wide, low opening
                case Visemes.U: tx = 0.78f; ty = 3.6f; break;   // pursed: narrow, round
                case Visemes.E: tx = 1.25f; ty = 3.9f; break;   // between A and I
                case Visemes.O: tx = 0.95f; ty = 4.6f; break;   // rounded, taller than U
                default: tx = 1f; ty = 1f; break;               // silence / neutral consonant
            }
            if (shape.Open <= 0.01f) { tx = 1f; ty = 0.7f; }     // m, b, p: lips meet
            float gx = Mathf.Lerp(1f, tx, _w);
            float gy = Mathf.Lerp(1f, ty, _w);
            _x = Mathf.Lerp(_x, gx, 1f - Mathf.Exp(-dt * 22f));
            _y = Mathf.Lerp(_y, gy, 1f - Mathf.Exp(-dt * 22f));
            if (Line != null)
                Line.localScale = new Vector3(_lineScale.x * _x, _lineScale.y * _y, _lineScale.z);
            if (Lip != null) Lip.localPosition = _lipPos + Vector3.down * (0.010f * _w);
        }

        Visemes.Shape Shape()
        {
            var held = System.Environment.GetEnvironmentVariable("LEMURIAN_VISEME");
            if (!string.IsNullOrEmpty(held))
            {
                int v = Visemes.VowelOf(char.ToLowerInvariant(held[0]));
                if (v >= 0) return new Visemes.Shape { Vowel = v, Open = 1f };
            }
            if (!Speaking) return new Visemes.Shape { Vowel = -1, Open = 0f };
            if (_segs == null || _segs.Count == 0) _segs = Visemes.Build(base.Line, Duration);
            var s = Visemes.Sample(_segs, Elapsed);
            s.Open *= AudioLevel >= 0f
                ? Mathf.Clamp01(0.2f + AudioLevel * 3.2f)
                : 0.85f + 0.15f * Mathf.Abs(Mathf.Sin(Elapsed * 13f));
            return s;
        }
    }
}
