using System.Collections.Generic;
using UnityEngine;

namespace Lemurian
{
    /// Procedural UI art: a bevelled silver frame (9-slice) and one icon per skill, drawn with distance fields. No image files.
    public static class Icons
    {
        const int S = 56;
        static readonly Dictionary<ushort, Texture2D> Cache = new Dictionary<ushort, Texture2D>();
        static Texture2D _frame;

        // ---------------------------------------------------------------- frame

        /// Silver bevelled frame with a gold gem in each corner and a transparent middle. Use as a 9-slice with border 14.
        public static Texture2D Frame()
        {
            if (_frame != null) return _frame;
            const int N = 48;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int d = Mathf.Min(Mathf.Min(x, y), Mathf.Min(N - 1 - x, N - 1 - y));
                    float lit = 1f - (x + (N - 1 - y)) / (2f * (N - 1)); // light from the top-left
                    Color c = new Color(0, 0, 0, 0);
                    if (d == 0) c = new Color(0.05f, 0.05f, 0.06f, 1f);
                    else if (d <= 2) c = Color.Lerp(new Color(0.45f, 0.47f, 0.52f), new Color(0.95f, 0.96f, 1f), lit);
                    else if (d <= 5) c = Color.Lerp(new Color(0.30f, 0.32f, 0.37f), new Color(0.68f, 0.70f, 0.76f), lit);
                    else if (d == 6) c = new Color(0.10f, 0.10f, 0.12f, 1f);
                    else if (d == 7) c = new Color(0.20f, 0.17f, 0.12f, 0.9f);
                    // Corner gems.
                    foreach (var cx in new[] { 6, N - 7 })
                        foreach (var cy in new[] { 6, N - 7 })
                        {
                            float dd = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                            if (dd < 4.2f) c = Color.Lerp(new Color(0.55f, 0.38f, 0.10f), new Color(1f, 0.88f, 0.45f), Mathf.Clamp01(1f - dd / 4.2f + (x - cx) * -0.04f));
                            else if (dd < 5.2f) c = new Color(0.12f, 0.09f, 0.04f, 1f);
                        }
                    t.SetPixel(x, y, c);
                }
            t.Apply();
            _frame = t;
            return t;
        }

        // ---------------------------------------------------------------- skill icons

        static float Seg(float px, float py, float ax, float ay, float bx, float by)
        {
            float dx = bx - ax, dy = by - ay, l2 = dx * dx + dy * dy;
            float t = l2 < 1e-5f ? 0f : Mathf.Clamp01(((px - ax) * dx + (py - ay) * dy) / l2);
            float qx = ax + dx * t - px, qy = ay + dy * t - py;
            return Mathf.Sqrt(qx * qx + qy * qy);
        }

        static float Circ(float px, float py, float cx, float cy) { return Mathf.Sqrt((px - cx) * (px - cx) + (py - cy) * (py - cy)); }

        /// Returns coverage 0..1 of the symbol for skill `id` at pixel (x, y) in 0..1 space (y up).
        static float Glyph(ushort id, float x, float y)
        {
            float w = 0.06f; // stroke half-width
            float a = 0f;
            System.Func<float, float> edge = d => Mathf.Clamp01((w - d) / 0.02f + 0.5f);
            float S(float ax, float ay, float bx, float by) { return edge(Seg(x, y, ax, ay, bx, by)); }
            float C(float cx, float cy, float r) { return edge(Mathf.Abs(Circ(x, y, cx, cy) - r)); }
            float D(float cx, float cy, float r) { return edge(Circ(x, y, cx, cy) - r); }
            float M2(float p, float q) { return Mathf.Max(p, q); }
            float M3(float p, float q, float r) { return Mathf.Max(p, Mathf.Max(q, r)); }
            float M4(float p, float q, float r, float t) { return Mathf.Max(Mathf.Max(p, q), Mathf.Max(r, t)); }
            // Shield outline: a square top and a point at the bottom.
            float Shield(float cx, float cy, float s) { return M3(S(cx - s, cy + s, cx + s, cy + s), M2(S(cx - s, cy + s, cx - s, cy - s * 0.2f), S(cx + s, cy + s, cx + s, cy - s * 0.2f)), M2(S(cx - s, cy - s * 0.2f, cx, cy - s * 1.3f), S(cx + s, cy - s * 0.2f, cx, cy - s * 1.3f))); }
            // Arrow from a to b with a head.
            float Arrow(float ax, float ay, float bx, float by) { float dx = bx - ax, dy = by - ay, l = Mathf.Sqrt(dx * dx + dy * dy) + 1e-5f; float hx = dx / l, hy = dy / l; return M3(S(ax, ay, bx, by), S(bx, by, bx - hx * 0.22f - hy * 0.14f, by - hy * 0.22f + hx * 0.14f), S(bx, by, bx - hx * 0.22f + hy * 0.14f, by - hy * 0.22f - hx * 0.14f)); }
            switch (id)
            {
                // Base jobs: Blade steel, Bolt gunplay, Weave art.
                case 101: a = Mathf.Max(edge(Seg(x, y, 0.16f, 0.16f, 0.86f, 0.86f)), edge(Seg(x, y, 0.3f, 0.72f, 0.72f, 0.3f))); break;                     // rising cut
                case 102: a = Mathf.Max(edge(Seg(x, y, 0.5f, 0.14f, 0.14f, 0.84f)), Mathf.Max(edge(Seg(x, y, 0.5f, 0.14f, 0.5f, 0.9f)), edge(Seg(x, y, 0.5f, 0.14f, 0.86f, 0.84f)))); break; // breaker's arc
                case 103: a = Mathf.Max(edge(Seg(x, y, 0.1f, 0.35f, 0.42f, 0.5f)), Mathf.Max(edge(Seg(x, y, 0.42f, 0.5f, 0.1f, 0.65f)), Mathf.Max(edge(Seg(x, y, 0.44f, 0.35f, 0.76f, 0.5f)), Mathf.Max(edge(Seg(x, y, 0.76f, 0.5f, 0.44f, 0.65f)), edge(Seg(x, y, 0.64f, 0.2f, 0.92f, 0.5f)))))); break; // closing step
                case 201: a = Mathf.Max(edge(Seg(x, y, 0.1f, 0.5f, 0.78f, 0.5f)), Mathf.Max(edge(Seg(x, y, 0.78f, 0.5f, 0.56f, 0.68f)), edge(Seg(x, y, 0.78f, 0.5f, 0.56f, 0.32f)))); break; // piercing shot
                case 202: a = Mathf.Max(edge(Seg(x, y, 0.1f, 0.36f, 0.9f, 0.36f)), Mathf.Max(edge(Seg(x, y, 0.1f, 0.64f, 0.9f, 0.64f)), edge(Seg(x, y, 0.62f, 0.2f, 0.62f, 0.8f)))); break; // raking line
                case 203: a = Mathf.Max(edge(Seg(x, y, 0.5f, 0.1f, 0.16f, 0.84f)), Mathf.Max(edge(Seg(x, y, 0.5f, 0.1f, 0.5f, 0.9f)), Mathf.Max(edge(Seg(x, y, 0.5f, 0.1f, 0.84f, 0.84f)), edge(Circ(x, y, 0.5f, 0.14f) - 0.06f)))); break; // scatter volley
                case 301: a = Mathf.Max(edge(Seg(x, y, 0.16f, 0.18f, 0.6f, 0.62f)), Mathf.Max(edge(Seg(x, y, 0.6f, 0.62f, 0.82f, 0.86f)), edge(Circ(x, y, 0.24f, 0.24f) - 0.07f))); break; // spark dart
                case 302: a = Mathf.Max(edge(Mathf.Abs(Circ(x, y, 0.5f, 0.5f) - 0.12f)), Mathf.Max(edge(Mathf.Abs(Circ(x, y, 0.5f, 0.5f) - 0.3f)), Mathf.Max(edge(Seg(x, y, 0.5f, 0.5f, 0.5f, 0.9f)), edge(Seg(x, y, 0.5f, 0.5f, 0.86f, 0.66f))))); break; // ember bloom
                case 303: a = Mathf.Max(edge(Seg(x, y, 0.12f, 0.7f, 0.36f, 0.3f)), Mathf.Max(edge(Seg(x, y, 0.36f, 0.3f, 0.6f, 0.7f)), Mathf.Max(edge(Seg(x, y, 0.6f, 0.7f, 0.86f, 0.3f)), edge(Seg(x, y, 0.86f, 0.3f, 0.9f, 0.52f))))); break; // arc surge
                case 401: a = Mathf.Max(edge(Seg(x, y, 0.15f, 0.2f, 0.85f, 0.8f)), edge(Seg(x, y, 0.3f, 0.12f, 0.92f, 0.62f))); break;                      // flame cut slash
                case 402: a = Mathf.Max(edge(Seg(x, y, 0.1f, 0.5f, 0.82f, 0.5f)), Mathf.Max(edge(Seg(x, y, 0.82f, 0.5f, 0.6f, 0.72f)), Mathf.Max(edge(Seg(x, y, 0.82f, 0.5f, 0.6f, 0.28f)), edge(Seg(x, y, 0.92f, 0.2f, 0.92f, 0.8f))))); break; // oathstrike dash
                case 403: a = Mathf.Max(edge(Seg(x, y, 0.5f, 0.1f, 0.12f, 0.82f)), Mathf.Max(edge(Seg(x, y, 0.5f, 0.1f, 0.5f, 0.88f)), edge(Seg(x, y, 0.5f, 0.1f, 0.88f, 0.82f)))); break; // pyre cleave fan
                case 501: a = Mathf.Max(edge(Seg(x, y, 0.2f, 0.45f, 0.5f, 0.8f)), Mathf.Max(edge(Seg(x, y, 0.5f, 0.8f, 0.8f, 0.45f)), Mathf.Max(edge(Seg(x, y, 0.2f, 0.18f, 0.5f, 0.5f)), edge(Seg(x, y, 0.5f, 0.5f, 0.8f, 0.18f))))); break; // leap chevrons
                case 502: a = Mathf.Max(edge(Seg(x, y, 0.1f, 0.35f, 0.3f, 0.68f)), Mathf.Max(edge(Seg(x, y, 0.3f, 0.68f, 0.5f, 0.45f)), Mathf.Max(edge(Seg(x, y, 0.5f, 0.45f, 0.7f, 0.68f)), edge(Seg(x, y, 0.7f, 0.68f, 0.9f, 0.35f))))); break; // glide wings
                case 503: a = Mathf.Max(edge(Seg(x, y, 0.2f, 0.8f, 0.5f, 0.45f)), Mathf.Max(edge(Seg(x, y, 0.5f, 0.45f, 0.8f, 0.8f)), Mathf.Max(edge(Seg(x, y, 0.2f, 0.52f, 0.5f, 0.17f)), edge(Seg(x, y, 0.5f, 0.17f, 0.8f, 0.52f))))); break; // dive
                case 601: a = Mathf.Max(edge(Circ(x, y, 0.5f, 0.5f) - 0.12f), Mathf.Max(edge(Seg(x, y, 0.5f, 0.1f, 0.5f, 0.9f)), edge(Seg(x, y, 0.1f, 0.5f, 0.9f, 0.5f)))); break; // spark hurl
                case 602: a = Mathf.Max(edge(Mathf.Abs(Circ(x, y, 0.5f, 0.5f) - 0.34f)), edge(Circ(x, y, 0.5f, 0.5f) - 0.1f)); break;                        // ember ward
                case 603: a = Mathf.Max(edge(Circ(x, y, 0.3f, 0.7f) - 0.07f), Mathf.Max(edge(Circ(x, y, 0.7f, 0.7f) - 0.07f), Mathf.Max(edge(Circ(x, y, 0.5f, 0.45f) - 0.09f), Mathf.Max(edge(Circ(x, y, 0.25f, 0.25f) - 0.06f), edge(Circ(x, y, 0.75f, 0.25f) - 0.06f))))); break; // cinders
                // Wave two of the base jobs.
                case 104: a = M4(S(0.2f, 0.12f, 0.86f, 0.5f), S(0.14f, 0.32f, 0.72f, 0.72f), S(0.3f, 0.66f, 0.86f, 0.86f), C(0.42f, 0.46f, 0.13f)); break; // reefbreaker fan
                case 105: a = M3(Arrow(0.15f, 0.3f, 0.8f, 0.3f), S(0.16f, 0.56f, 0.42f, 0.68f), S(0.42f, 0.68f, 0.7f, 0.56f)); a = M2(a, S(0.5f, 0.56f, 0.78f, 0.68f)); break; // undertow step
                case 106: a = M3(S(0.5f, 0.12f, 0.5f, 0.66f), S(0.26f, 0.66f, 0.74f, 0.66f), C(0.5f, 0.66f, 0.24f)); break; // tidefall slam
                case 204: a = M3(Arrow(0.12f, 0.5f, 0.8f, 0.5f), S(0.2f, 0.28f, 0.5f, 0.18f), S(0.2f, 0.72f, 0.5f, 0.82f)); break; // saltwind shot
                case 205: a = M3(S(0.14f, 0.2f, 0.66f, 0.8f), S(0.14f, 0.8f, 0.66f, 0.2f), Arrow(0.5f, 0.5f, 0.88f, 0.5f)); break; // crossfire lane
                case 206: a = M3(Arrow(0.14f, 0.5f, 0.84f, 0.5f), Arrow(0.22f, 0.3f, 0.8f, 0.2f), Arrow(0.22f, 0.7f, 0.8f, 0.8f)); break; // rigging volley
                case 304: a = M3(S(0.1f, 0.5f, 0.82f, 0.5f), S(0.82f, 0.5f, 0.62f, 0.64f), S(0.82f, 0.5f, 0.62f, 0.36f)); a = M2(a, D(0.22f, 0.5f, 0.09f)); break; // tideglass lance
                case 305: a = M3(C(0.5f, 0.5f, 0.24f), D(0.5f, 0.5f, 0.08f), S(0.5f, 0.5f, 0.5f, 0.86f)); break; // cinderwell
                case 306: a = M3(D(0.5f, 0.42f, 0.17f), S(0.5f, 0.18f, 0.5f, 0.62f), M2(S(0.32f, 0.58f, 0.68f, 0.58f), S(0.36f, 0.76f, 0.64f, 0.76f))); break; // drownmark
                // Lattice Gunner.
                case 1007: a = M4(C(0.5f, 0.5f, 0.3f), C(0.5f, 0.5f, 0.13f), S(0.5f, 0.5f, 0.5f, 0.86f), M2(S(0.5f, 0.5f, 0.78f, 0.32f), S(0.5f, 0.5f, 0.22f, 0.68f))); break; // overclock
                case 1008: a = M4(S(0.18f, 0.24f, 0.82f, 0.24f), S(0.32f, 0.24f, 0.32f, 0.76f), S(0.5f, 0.76f, 0.82f, 0.62f), M2(D(0.32f, 0.82f, 0.07f), D(0.5f, 0.82f, 0.07f))); break; // anchor turret
                case 1009: a = M4(S(0.16f, 0.3f, 0.84f, 0.3f), S(0.16f, 0.5f, 0.84f, 0.5f), S(0.16f, 0.7f, 0.84f, 0.7f), Arrow(0.16f, 0.5f, 0.88f, 0.5f)); break; // rail cascade
                case 1010: a = M4(S(0.2f, 0.5f, 0.52f, 0.22f), S(0.2f, 0.5f, 0.52f, 0.78f), S(0.52f, 0.22f, 0.62f, 0.5f), S(0.52f, 0.78f, 0.62f, 0.5f)); a = M2(a, S(0.64f, 0.5f, 0.88f, 0.5f)); break; // overpressure vent
                case 1011: a = M4(S(0.16f, 0.2f, 0.84f, 0.2f), S(0.16f, 0.5f, 0.84f, 0.5f), S(0.16f, 0.8f, 0.84f, 0.8f), M2(S(0.3f, 0.16f, 0.3f, 0.84f), S(0.7f, 0.16f, 0.7f, 0.84f))); break; // arc net
                case 1012: a = M3(Arrow(0.1f, 0.5f, 0.9f, 0.5f), S(0.32f, 0.38f, 0.32f, 0.62f), S(0.58f, 0.38f, 0.58f, 0.62f)); break; // lattice lance
                // Forgewright.
                case 2007: a = M2(S(0.5f, 0.16f, 0.5f, 0.84f), S(0.18f, 0.5f, 0.82f, 0.5f)); break; // field repair
                case 2008: a = M2(Shield(0.5f, 0.5f, 0.28f), S(0.34f, 0.5f, 0.66f, 0.5f)); break; // wardplate
                case 2009: a = M3(C(0.5f, 0.5f, 0.26f), C(0.5f, 0.5f, 0.13f), M2(S(0.24f, 0.76f, 0.42f, 0.58f), S(0.58f, 0.42f, 0.76f, 0.24f))); break; // binding sigil
                case 2010: a = M4(S(0.5f, 0.18f, 0.5f, 0.82f), S(0.2f, 0.5f, 0.8f, 0.5f), S(0.5f, 0.3f, 0.5f, 0.7f), S(0.3f, 0.5f, 0.7f, 0.5f)); break; // greater repair
                case 2011: a = M4(S(0.16f, 0.2f, 0.84f, 0.2f), S(0.16f, 0.5f, 0.84f, 0.5f), S(0.16f, 0.8f, 0.84f, 0.8f), D(0.5f, 0.5f, 0.08f)); break; // cinder lattice
                case 2012: a = M2(Shield(0.5f, 0.5f, 0.28f), M2(S(0.26f, 0.38f, 0.5f, 0.3f), S(0.5f, 0.3f, 0.74f, 0.38f))); break; // tidewall
                // Aegis Warden.
                case 3007: a = M3(Shield(0.5f, 0.5f, 0.3f), S(0.5f, 0.3f, 0.38f, 0.56f), M2(S(0.5f, 0.3f, 0.62f, 0.56f), S(0.38f, 0.56f, 0.62f, 0.56f))); break; // crystal guard
                case 3008: a = M3(C(0.5f, 0.5f, 0.12f), C(0.5f, 0.5f, 0.25f), C(0.5f, 0.5f, 0.36f)); break; // taunt pulse
                case 3009: a = M4(C(0.35f, 0.5f, 0.13f), C(0.65f, 0.5f, 0.13f), S(0.48f, 0.5f, 0.52f, 0.5f), M2(S(0.35f, 0.37f, 0.35f, 0.63f), S(0.65f, 0.37f, 0.65f, 0.63f))); break; // bulwark link
                case 3010: a = M3(Shield(0.5f, 0.5f, 0.33f), Shield(0.5f, 0.5f, 0.2f), D(0.5f, 0.54f, 0.06f)); break; // bastion guard
                case 3011: a = M4(D(0.26f, 0.5f, 0.09f), S(0.38f, 0.3f, 0.82f, 0.2f), S(0.38f, 0.5f, 0.9f, 0.5f), S(0.38f, 0.7f, 0.82f, 0.8f)); break; // warden's roar
                case 3012: a = M3(Shield(0.5f, 0.5f, 0.28f), S(0.16f, 0.16f, 0.3f, 0.3f), M2(S(0.84f, 0.16f, 0.7f, 0.3f), S(0.5f, 0.86f, 0.5f, 0.7f))); break; // aegis crush
                // Emberblade.
                case 4007: a = M2(Arrow(0.16f, 0.16f, 0.84f, 0.84f), S(0.3f, 0.18f, 0.82f, 0.7f)); break; // oathstrike
                case 4008: a = M3(S(0.5f, 0.12f, 0.16f, 0.84f), S(0.5f, 0.12f, 0.84f, 0.84f), S(0.5f, 0.12f, 0.5f, 0.72f)); break; // pyre cleave
                case 4009: a = M3(D(0.5f, 0.36f, 0.16f), S(0.5f, 0.2f, 0.5f, 0.7f), S(0.34f, 0.68f, 0.66f, 0.68f)); break; // ember brand
                case 4010: a = M3(S(0.5f, 0.1f, 0.5f, 0.7f), S(0.28f, 0.5f, 0.5f, 0.7f), M2(S(0.72f, 0.5f, 0.5f, 0.7f), S(0.3f, 0.84f, 0.7f, 0.84f))); break; // ashen verdict
                case 4011: a = M4(S(0.12f, 0.5f, 0.8f, 0.5f), S(0.3f, 0.3f, 0.74f, 0.3f), S(0.3f, 0.7f, 0.74f, 0.7f), C(0.56f, 0.5f, 0.24f)); break; // firestorm arc
                case 4012: a = M3(S(0.5f, 0.1f, 0.5f, 0.64f), S(0.24f, 0.56f, 0.76f, 0.56f), M2(S(0.18f, 0.82f, 0.36f, 0.68f), S(0.82f, 0.82f, 0.64f, 0.68f))); break; // skyfall cleave
                // Windrider.
                case 5007: a = M3(Arrow(0.5f, 0.16f, 0.5f, 0.82f), S(0.22f, 0.4f, 0.5f, 0.2f), S(0.78f, 0.4f, 0.5f, 0.2f)); break; // updraft leap
                case 5008: a = M4(S(0.12f, 0.62f, 0.5f, 0.38f), S(0.5f, 0.38f, 0.88f, 0.62f), S(0.12f, 0.44f, 0.5f, 0.22f), S(0.5f, 0.22f, 0.88f, 0.44f)); break; // glide
                case 5009: a = M3(Arrow(0.5f, 0.78f, 0.5f, 0.18f), S(0.22f, 0.62f, 0.5f, 0.82f), S(0.78f, 0.62f, 0.5f, 0.82f)); break; // talon dive
                case 5010: a = M4(S(0.1f, 0.56f, 0.5f, 0.36f), S(0.5f, 0.36f, 0.9f, 0.56f), S(0.1f, 0.74f, 0.5f, 0.54f), S(0.5f, 0.54f, 0.9f, 0.74f)); break; // long glide
                case 5011: a = M3(S(0.14f, 0.3f, 0.78f, 0.3f), S(0.22f, 0.5f, 0.86f, 0.5f), S(0.14f, 0.7f, 0.78f, 0.7f)); break; // wind shear
                case 5012: a = M3(Arrow(0.5f, 0.12f, 0.5f, 0.7f), S(0.2f, 0.72f, 0.8f, 0.72f), M2(S(0.3f, 0.86f, 0.5f, 0.7f), S(0.7f, 0.86f, 0.5f, 0.7f))); break; // stormfall dive
                // Pyre-caller.
                case 6007: a = M3(C(0.5f, 0.5f, 0.3f), D(0.5f, 0.44f, 0.1f), S(0.5f, 0.28f, 0.5f, 0.72f)); break; // ember ward
                case 6008: a = M4(D(0.28f, 0.3f, 0.07f), D(0.5f, 0.2f, 0.06f), D(0.72f, 0.32f, 0.07f), M2(D(0.38f, 0.62f, 0.06f), D(0.62f, 0.6f, 0.06f))); break; // storm of cinders
                case 6009: a = M3(Arrow(0.1f, 0.5f, 0.8f, 0.5f), D(0.7f, 0.32f, 0.08f), D(0.7f, 0.68f, 0.08f)); break; // cinder lance
                case 6010: a = M4(S(0.5f, 0.14f, 0.5f, 0.86f), S(0.14f, 0.5f, 0.86f, 0.5f), S(0.24f, 0.24f, 0.76f, 0.76f), S(0.24f, 0.76f, 0.76f, 0.24f)); break; // pyre nova
                case 6011: a = M4(D(0.26f, 0.28f, 0.06f), D(0.5f, 0.36f, 0.06f), D(0.74f, 0.26f, 0.06f), M2(D(0.36f, 0.6f, 0.06f), D(0.64f, 0.62f, 0.06f))); break; // ashfall
                case 6012: a = M4(S(0.18f, 0.6f, 0.18f, 0.4f), S(0.82f, 0.6f, 0.82f, 0.4f), S(0.18f, 0.4f, 0.5f, 0.22f), M2(S(0.5f, 0.22f, 0.82f, 0.4f), S(0.3f, 0.7f, 0.7f, 0.7f))); break; // cinder crown
                case 900: a = Mathf.Max(edge(Seg(x, y, 0.5f, 0.15f, 0.5f, 0.55f)), Mathf.Max(edge(Circ(x, y, 0.5f, 0.35f) - 0.2f), Mathf.Max(edge(Seg(x, y, 0.42f, 0.78f, 0.58f, 0.78f)), edge(Seg(x, y, 0.5f, 0.55f, 0.5f, 0.8f))))); break; // jamu flask
                default: a = edge(Circ(x, y, 0.5f, 0.5f) - 0.2f); break;
            }
            return a;
        }

        /// Icon background and symbol colours by skill family.
        static void Palette(ushort id, out Color top, out Color bottom, out Color ink)
        {
            if (id == 900) { top = new Color(0.30f, 0.45f, 0.12f); bottom = new Color(0.08f, 0.15f, 0.05f); ink = new Color(1f, 0.92f, 0.45f); return; }
            if (id >= 6000) { top = new Color(0.58f, 0.25f, 0.08f); bottom = new Color(0.16f, 0.06f, 0.03f); ink = new Color(1f, 0.86f, 0.45f); return; }
            if (id >= 5000) { top = new Color(0.32f, 0.44f, 0.46f); bottom = new Color(0.08f, 0.12f, 0.14f); ink = new Color(0.85f, 1f, 0.9f); return; }
            if (id >= 4000) { top = new Color(0.62f, 0.20f, 0.06f); bottom = new Color(0.18f, 0.05f, 0.03f); ink = new Color(1f, 0.82f, 0.4f); return; }
            if (id >= 3000) { top = new Color(0.08f, 0.40f, 0.46f); bottom = new Color(0.02f, 0.10f, 0.14f); ink = new Color(0.7f, 1f, 1f); return; }
            if (id >= 2000) { top = new Color(0.55f, 0.25f, 0.08f); bottom = new Color(0.15f, 0.06f, 0.03f); ink = new Color(1f, 0.88f, 0.5f); return; }
            if (id >= 1000) { top = new Color(0.55f, 0.36f, 0.08f); bottom = new Color(0.14f, 0.09f, 0.03f); ink = new Color(1f, 0.92f, 0.55f); return; }
            if (id >= 400) { top = new Color(0.62f, 0.20f, 0.06f); bottom = new Color(0.18f, 0.05f, 0.03f); ink = new Color(1f, 0.82f, 0.4f); return; }
            if (id >= 300) { top = new Color(0.58f, 0.25f, 0.08f); bottom = new Color(0.16f, 0.06f, 0.03f); ink = new Color(1f, 0.86f, 0.45f); return; } // Weave: ember art
            if (id >= 200) { top = new Color(0.55f, 0.36f, 0.08f); bottom = new Color(0.14f, 0.09f, 0.03f); ink = new Color(1f, 0.92f, 0.55f); return; } // Bolt: brass and powder
            top = new Color(0.08f, 0.40f, 0.46f); bottom = new Color(0.02f, 0.10f, 0.14f); ink = new Color(0.7f, 1f, 1f); // Blade: worn steel
        }

        public static Texture2D For(ushort id)
        {
            Texture2D t;
            if (Cache.TryGetValue(id, out t)) return t;
            t = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            Color top, bottom, ink;
            Palette(id, out top, out bottom, out ink);
            for (int py = 0; py < S; py++)
                for (int px = 0; px < S; px++)
                {
                    float x = (px + 0.5f) / S, y = (py + 0.5f) / S;
                    float r = Circ(x, y, 0.5f, 0.5f);
                    if (r > 0.5f) { t.SetPixel(px, py, new Color(0, 0, 0, 0)); continue; }
                    Color bg = Color.Lerp(bottom, top, y);
                    float rim = Mathf.Clamp01((r - 0.40f) / 0.1f);
                    bg = Color.Lerp(bg, new Color(0.04f, 0.04f, 0.05f), rim * 0.8f);
                    float shine = Mathf.Clamp01(0.5f - r) * Mathf.Clamp01(y - 0.55f) * 0.5f; // gloss on the upper half
                    bg += new Color(shine, shine, shine, 0f);
                    float a = Glyph(id, x, y);
                    // Soft glow around the symbol, then the symbol itself.
                    Color c = Color.Lerp(bg, ink, a);
                    c.a = 1f;
                    t.SetPixel(px, py, c);
                }
            t.Apply();
            Cache[id] = t;
            return t;
        }
    }
}
