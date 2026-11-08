using System.Collections.Generic;
using UnityEngine;

namespace Lemurian
{
    /// Text to mouth shapes. A spoken line is cut into syllables: every vowel is a segment that holds its own
    /// shape, a stop consonant (m, b, p) closes the lips, other consonants leave the mouth almost shut, and a space
    /// or a pause is a short neutral gap. Indonesian has clean open syllables, so this reads well without a
    /// phoneme dictionary; the open-source audio analysers (uLipSync and friends) do the same job from MFCCs.
    public static class Visemes
    {
        public const int A = 0, I = 1, U = 2, E = 3, O = 4;

        public struct Segment
        {
            public float Start, End;
            /// A..O, or -1 for silence / a neutral consonant.
            public int Vowel;
            /// How far the lips part: 1 for a vowel, 0 for a closed stop, about 0.2 for other consonants.
            public float Open;
        }

        public struct Shape
        {
            public int Vowel;
            public float Open;
        }

        /// Build a timeline covering roughly `seconds`. Durations are in syllable units, then scaled so the line
        /// fits the audio: short lines stretch, long lines speak faster, so the mouth stays in step with a clip.
        public static List<Segment> Build(string text, float seconds)
        {
            var segs = new List<Segment>();
            if (string.IsNullOrEmpty(text)) return segs;
            float total = 0f;
            string s = text.ToLowerInvariant();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                int v = VowelOf(c);
                if (v >= 0)
                {
                    // Two vowels in a row (Indonesian "ai", "au", "oi") glide: the first holds, the second closes.
                    bool glide = i + 1 < s.Length && VowelOf(s[i + 1]) >= 0;
                    float d = glide ? 0.55f : 1f;
                    segs.Add(new Segment { Start = total, End = total + d, Vowel = v, Open = 1f });
                    total += d;
                    continue;
                }
                float w;
                float open;
                if (IsStop(c)) { w = 0.3f; open = 0f; }          // m, b, p: lips together
                else if (c == ' ' || c == '\n' || c == '\t') { w = 0.35f; open = 0f; }
                else if (c == '.' || c == ',' || c == '!' || c == '?' || c == ';' || c == ':') { w = 0.45f; open = 0f; }
                else if (char.IsLetter(c)) { w = 0.28f; open = 0.18f; }  // voiced consonants barely part the lips
                else continue;                                   // digits, quotes, markup: no time, no shape
                segs.Add(new Segment { Start = total, End = total + w, Vowel = -1, Open = open });
                total += w;
            }
            if (total <= 0f) return segs;

            // Stretch to the requested duration. A floor keeps very short lines from flickering.
            float scale = Mathf.Max(0.35f, seconds) / total;
            for (int i = 0; i < segs.Count; i++)
            {
                var g = segs[i];
                g.Start *= scale;
                g.End = Mathf.Min(g.End * scale, Mathf.Max(0.35f, seconds));
                segs[i] = g;
            }
            return segs;
        }

        /// The shape at `t` seconds into the line. Past the end the mouth rests.
        public static Shape Sample(List<Segment> segs, float t)
        {
            if (segs == null || segs.Count == 0) return new Shape { Vowel = -1, Open = 0f };
            int lo = 0, hi = segs.Count - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                var g = segs[mid];
                if (t < g.Start) hi = mid - 1;
                else if (t >= g.End) lo = mid + 1;
                else return new Shape { Vowel = g.Vowel, Open = g.Open };
            }
            return new Shape { Vowel = -1, Open = 0f };
        }

        /// Latin vowels, including the accented forms a story line may carry.
        public static int VowelOf(char c)
        {
            switch (c)
            {
                case 'a': case 'á': case 'à': case 'â': case 'ä': return A;
                case 'i': case 'í': case 'ì': case 'î': case 'ï': return I;
                case 'u': case 'ú': case 'ù': case 'û': case 'ü': return U;
                case 'e': case 'é': case 'è': case 'ê': case 'ë': return E;
                case 'o': case 'ó': case 'ò': case 'ô': case 'ö': return O;
                default: return -1;
            }
        }

        static bool IsStop(char c)
        {
            return c == 'm' || c == 'b' || c == 'p';
        }
    }
}
