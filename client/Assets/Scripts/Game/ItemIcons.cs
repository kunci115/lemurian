using System.Collections.Generic;
using Lemurian.Net;
using UnityEngine;

namespace Lemurian
{
    /// Item icons drawn in code (no image files): potions, armor silhouettes per slot, weapons per type, shields, rings, amulets,
    /// satchels and loot. Gear is tinted by its kingdom family (derived from the item id), consumables by what they restore.
    public static class ItemIcons
    {
        const int N = 64;
        static readonly Dictionary<string, Texture2D> Cache = new Dictionary<string, Texture2D>();

        sealed class Cv
        {
            public readonly Color32[] P = new Color32[N * N];
            public Color32 Main, Dark, Light, Accent;

            public void Px(int x, int y, Color32 c) { if (x >= 0 && x < N && y >= 0 && y < N) P[y * N + x] = c; }

            public void Rect(float x0, float y0, float x1, float y1, Color32 c)
            {
                for (int y = Mathf.Max(0, (int)y0); y < Mathf.Min(N, (int)y1 + 1); y++)
                    for (int x = Mathf.Max(0, (int)x0); x < Mathf.Min(N, (int)x1 + 1); x++) P[y * N + x] = c;
            }

            public void Circle(float cx, float cy, float r, Color32 c, float sx = 1f, float sy = 1f)
            {
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        float dx = (x - cx) / sx, dy = (y - cy) / sy;
                        if (dx * dx + dy * dy <= r * r) P[y * N + x] = c;
                    }
            }

            public void Ring(float cx, float cy, float r0, float r1, Color32 c)
            {
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                        if (d >= r0 && d <= r1) P[y * N + x] = c;
                    }
            }

            public void Poly(Vector2[] v, Color32 c)
            {
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        bool inside = false;
                        for (int i = 0, j = v.Length - 1; i < v.Length; j = i++)
                            if ((v[i].y > y) != (v[j].y > y) && x < (v[j].x - v[i].x) * (y - v[i].y) / (v[j].y - v[i].y) + v[i].x) inside = !inside;
                        if (inside) P[y * N + x] = c;
                    }
            }

            public void Line(float x0, float y0, float x1, float y1, float w, Color32 c)
            {
                int steps = (int)(Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0)) * 2) + 1;
                for (int i = 0; i <= steps; i++)
                {
                    float t = i / (float)steps;
                    Circle(Mathf.Lerp(x0, x1, t), Mathf.Lerp(y0, y1, t), w * 0.5f, c);
                }
            }

            /// Shading and a dark outline: a light edge on top-left, a shadow bottom-right, then a 2 px outline around the silhouette.
            public Texture2D Finish()
            {
                var src = (Color32[])P.Clone();
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        var c = src[y * N + x];
                        if (c.a == 0) continue;
                        bool edgeTL = (x > 0 && src[y * N + x - 1].a == 0) || (y < N - 1 && src[(y + 1) * N + x].a == 0);
                        bool edgeBR = (x < N - 1 && src[y * N + x + 1].a == 0) || (y > 0 && src[(y - 1) * N + x].a == 0);
                        float k = 1.12f - 0.28f * (y / (float)N);                  // lighter on top
                        if (edgeTL) k += 0.22f; if (edgeBR) k -= 0.22f;
                        P[y * N + x] = new Color32((byte)Mathf.Clamp(c.r * k, 0, 255), (byte)Mathf.Clamp(c.g * k, 0, 255), (byte)Mathf.Clamp(c.b * k, 0, 255), c.a);
                    }
                for (int pass = 0; pass < 2; pass++)
                {
                    var cur = (Color32[])P.Clone();
                    for (int y = 0; y < N; y++)
                        for (int x = 0; x < N; x++)
                        {
                            if (cur[y * N + x].a != 0) continue;
                            bool near = (x > 0 && cur[y * N + x - 1].a != 0 && cur[y * N + x - 1].r != 9) || (x < N - 1 && cur[y * N + x + 1].a != 0 && cur[y * N + x + 1].r != 9)
                                     || (y > 0 && cur[(y - 1) * N + x].a != 0 && cur[(y - 1) * N + x].r != 9) || (y < N - 1 && cur[(y + 1) * N + x].a != 0 && cur[(y + 1) * N + x].r != 9);
                            if (near) P[y * N + x] = new Color32(9, 8, 10, 235);
                        }
                }
                var t = new Texture2D(N, N, TextureFormat.RGBA32, true) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                t.SetPixels32(P); t.Apply(true);
                return t;
            }
        }

        static Color32 C(float r, float g, float b, float a = 1f) { return new Color32((byte)(Mathf.Clamp01(r) * 255), (byte)(Mathf.Clamp01(g) * 255), (byte)(Mathf.Clamp01(b) * 255), (byte)(a * 255)); }
        static Color32 Mul(Color32 c, float k) { return new Color32((byte)Mathf.Clamp(c.r * k, 0, 255), (byte)Mathf.Clamp(c.g * k, 0, 255), (byte)Mathf.Clamp(c.b * k, 0, 255), c.a); }

        // One palette per gear family, in gear.rs order (Kutai, Tarumanagara, ... Auric Tide). Six silhouette rows
        // keep the art cheap, but the colour and trim make every set's icon tell you which kingdom it came from.
        static readonly Color32[][] Fam =
        {
            new[] { C(0.62f, 0.46f, 0.26f), C(0.75f, 0.12f, 0.12f) },    // Kutai: rattan and red
            new[] { C(0.72f, 0.70f, 0.60f), C(0.18f, 0.26f, 0.52f) },    // Tarumanagara: linen and indigo
            new[] { C(0.46f, 0.36f, 0.26f), C(0.92f, 0.90f, 0.82f) },    // Singasari: hide and shell
            new[] { C(0.80f, 0.62f, 0.24f), C(0.14f, 0.24f, 0.55f) },    // Sriwijaya: brass and blue
            new[] { C(0.58f, 0.62f, 0.68f), C(0.70f, 0.40f, 0.22f) },    // Gowa: steel and copper
            new[] { C(0.95f, 0.80f, 0.32f), C(0.78f, 0.12f, 0.14f) },    // Majapahit: gold and red
            new[] { C(0.50f, 0.40f, 0.38f), C(0.95f, 0.45f, 0.16f) },    // Kahuripan: iron and ember
            new[] { C(0.70f, 0.52f, 0.30f), C(0.18f, 0.55f, 0.42f) },    // Dharmasraya: bronze and jade
            new[] { C(0.52f, 0.50f, 0.54f), C(0.85f, 0.30f, 0.15f) },    // Kediri: tempered steel and ash
            new[] { C(0.55f, 0.50f, 0.34f), C(0.22f, 0.35f, 0.55f) },    // Sunda: rattan-steel and batik
            new[] { C(0.72f, 0.55f, 0.26f), C(0.82f, 0.22f, 0.12f) },    // Pagaruyung: bronze and gold-red
            new[] { C(0.28f, 0.34f, 0.55f), C(0.82f, 0.62f, 0.24f) },    // Demak: indigo and brass
            new[] { C(0.32f, 0.30f, 0.34f), C(1.00f, 0.42f, 0.20f) },    // Ternate: basalt and coral ember
            new[] { C(0.68f, 0.50f, 0.24f), C(0.65f, 0.10f, 0.12f) },    // Banten: pepper brass and red
            new[] { C(0.60f, 0.64f, 0.70f), C(0.18f, 0.45f, 0.62f) },    // Bone: iron and shark blue
            new[] { C(0.88f, 0.72f, 0.36f), C(0.16f, 0.52f, 0.48f) },    // Aceh: gilt and sea green
            new[] { C(0.36f, 0.36f, 0.40f), C(0.92f, 0.92f, 0.88f) },    // Buleleng: black steel and poleng
            new[] { C(0.86f, 0.68f, 0.30f), C(0.12f, 0.50f, 0.55f) },    // Malaka: gilt and strait teal
            new[] { C(0.85f, 0.34f, 0.12f), C(1.00f, 0.62f, 0.15f) },    // Auric Ember: ember and orange
            new[] { C(0.20f, 0.48f, 0.68f), C(0.35f, 0.90f, 0.95f) },    // Auric Tide: tide and cyan
        };

        static int FamilyOf(ItemInfo it)
        {
            if (it.Id >= 10000 && it.Id < 12000) return Mathf.Clamp((int)(it.Id - 10000) / 100, 0, 19);
            return it.Level >= 11 ? 5 : it.Level >= 6 ? 3 : 1;
        }

        /// Drawing row of a family (0..5): starter sets keep their own silhouettes, every later set uses its
        /// people's plate (2/3) or carbon (4/5) shape, while the family palette still tells the sets apart.
        static int Variant(int fam) { return fam <= 1 ? fam : fam <= 3 ? fam : 4 + (fam & 1); }

        public static Texture2D For(ItemInfo it)
        {
            string key;
            if (it.Id > 9600 && it.Id <= 9604) key = "bag";
            else if (it.Usable) key = "potion:" + (it.Name.StartsWith("HP") ? "hp" : it.Name.StartsWith("FP") ? "fp" : "en") + (it.Name.Contains("(M)") ? "m" : "s");
            else if (it.Slot == 255) key = it.QuestItem ? "quest" : "junk:" + (it.Sell >= 100 ? 3 : it.Sell >= 18 ? 2 : 1) + ":" + (it.Id % 4);
            else key = "gear:" + FamilyOf(it) + ":" + it.Slot + ":" + (it.Slot == 5 ? it.WType : 0);
            Texture2D t;
            if (Cache.TryGetValue(key, out t)) return t;
            return Cache[key] = Draw(key, it);
        }

        static Texture2D Draw(string key, ItemInfo it)
        {
            var c = new Cv();
            if (key == "bag") { Bag(c, it); return c.Finish(); }
            if (key.StartsWith("potion")) { Potion(c, key); return c.Finish(); }
            if (key == "quest") { Scroll(c); return c.Finish(); }
            if (key.StartsWith("junk")) { Junk(c, key); return c.Finish(); }
            int family = FamilyOf(it);
            int fam = Variant(family);
            c.Main = Fam[family][0]; c.Dark = Mul(Fam[family][0], 0.6f); c.Light = Mul(Fam[family][0], 1.25f); c.Accent = Fam[family][1];
            switch (it.Slot)
            {
                case 0: Helmet(c, fam); break;
                case 1: Tunic(c, fam); break;
                case 2: Legs(c, fam); break;
                case 3: Glove(c); break;
                case 4: Boot(c); break;
                case 5: Weapon(c, it.WType, fam); break;
                case 6: Shield(c, fam); break;
                case 7: case 8: RingIcon(c); break;
                default: Amulet(c); break;
            }
            return c.Finish();
        }

        static void Potion(Cv c, string key)
        {
            Color32 liquid = key.Contains("hp") ? C(0.85f, 0.18f, 0.22f) : key.Contains("fp") ? C(0.25f, 0.50f, 0.95f) : C(0.55f, 0.85f, 0.25f);
            bool med = key.EndsWith("m");
            float r = med ? 19f : 16f;
            c.Circle(32, 24, r, C(0.78f, 0.86f, 0.9f));                    // glass
            c.Circle(32, 22, r - 3, liquid);                               // liquid
            c.Rect(26, 24 + r - 2, 38, 46 + (med ? 3 : 0), C(0.78f, 0.86f, 0.9f));   // neck
            c.Rect(28, 24 + r - 2, 36, 44 + (med ? 3 : 0), liquid);
            c.Rect(26, 48 + (med ? 3 : 0), 38, 54 + (med ? 3 : 0), C(0.55f, 0.36f, 0.2f));   // cork
            c.Circle(25, 29, 4, C(1f, 1f, 1f, 0.8f), 1f, 1.6f);            // glint
            if (med) c.Rect(24, 18, 40, 20, C(0.95f, 0.8f, 0.3f));          // gold band marks the stronger dose
        }

        static void Bag(Cv c, ItemInfo it)
        {
            c.Circle(32, 24, 22, C(0.55f, 0.38f, 0.2f), 1.15f, 0.95f);
            c.Poly(new[] { new Vector2(10, 36), new Vector2(54, 36), new Vector2(46, 56), new Vector2(18, 56) }, C(0.42f, 0.28f, 0.15f));
            c.Rect(26, 38, 38, 44, C(0.9f, 0.75f, 0.3f));
            c.Rect(29, 31, 35, 38, C(0.9f, 0.75f, 0.3f));
            c.Line(20, 56, 12, 62, 3, C(0.3f, 0.2f, 0.1f)); c.Line(44, 56, 52, 62, 3, C(0.3f, 0.2f, 0.1f));
        }

        static void Scroll(Cv c)
        {
            c.Rect(14, 14, 50, 50, C(0.85f, 0.78f, 0.58f));
            c.Rect(10, 12, 54, 18, C(0.55f, 0.4f, 0.22f)); c.Rect(10, 46, 54, 52, C(0.55f, 0.4f, 0.22f));
            for (int i = 0; i < 4; i++) c.Rect(20, 22 + i * 6, 44 - (i % 2) * 8, 24 + i * 6, C(0.3f, 0.3f, 0.35f));
            c.Circle(44, 24, 5, C(0.75f, 0.12f, 0.12f));
        }

        static void Junk(Cv c, string key)
        {
            int tier = key[5] - '0'; int v = int.Parse(key.Substring(key.LastIndexOf(':') + 1));
            Color32 col = tier == 3 ? C(0.95f, 0.78f, 0.3f) : tier == 2 ? C(0.35f, 0.82f, 0.85f) : C(0.65f, 0.66f, 0.7f);
            switch (v)
            {
                case 0: // crystal shard
                    c.Poly(new[] { new Vector2(32, 6), new Vector2(46, 24), new Vector2(40, 56), new Vector2(24, 56), new Vector2(18, 24) }, col);
                    c.Poly(new[] { new Vector2(32, 6), new Vector2(40, 56), new Vector2(32, 50) }, Mul(col, 0.75f)); break;
                case 1: // feather
                    c.Poly(new[] { new Vector2(18, 8), new Vector2(46, 30), new Vector2(50, 58), new Vector2(30, 46), new Vector2(16, 24) }, col);
                    c.Line(16, 8, 46, 50, 2.5f, Mul(col, 0.55f)); break;
                case 2: // scale / plate
                    c.Circle(32, 32, 22, col, 1f, 0.8f); c.Ring(32, 32, 10, 13, Mul(col, 0.6f)); c.Ring(32, 32, 3, 5, Mul(col, 0.6f)); break;
                default: // nugget
                    c.Poly(new[] { new Vector2(10, 22), new Vector2(26, 10), new Vector2(48, 14), new Vector2(56, 34), new Vector2(42, 52), new Vector2(18, 48) }, col);
                    c.Poly(new[] { new Vector2(26, 10), new Vector2(48, 14), new Vector2(40, 30) }, Mul(col, 1.2f)); break;
            }
        }

        static void Helmet(Cv c, int fam)
        {
            c.Circle(32, 30, 22, c.Main, 1f, 1.05f);
            c.Rect(8, 6, 56, 30, new Color32(0, 0, 0, 0));
            c.Circle(32, 30, 22, c.Main, 1f, 1.05f);
            c.Rect(8, 20, 56, 27, c.Accent);                                   // brow band
            c.Rect(12, 8, 52, 20, c.Main);
            c.Rect(24, 8, 40, 20, new Color32(30, 24, 30, 255));               // face opening
            if (fam == 0 || fam == 4) c.Poly(new[] { new Vector2(32, 48), new Vector2(40, 62), new Vector2(26, 56) }, c.Accent);   // plume
            if (fam == 5 || fam == 3) for (int i = -2; i <= 2; i++) c.Poly(new[] { new Vector2(32 + i * 6, 50), new Vector2(32 + i * 6 + 2, 62), new Vector2(32 + i * 6 - 2, 50) }, c.Light);
        }

        static void Tunic(Cv c, int fam)
        {
            c.Poly(new[] { new Vector2(20, 6), new Vector2(44, 6), new Vector2(48, 40), new Vector2(58, 48), new Vector2(54, 58), new Vector2(40, 52), new Vector2(34, 58), new Vector2(30, 58), new Vector2(24, 52), new Vector2(10, 58), new Vector2(6, 48), new Vector2(16, 40) }, c.Main);
            c.Poly(new[] { new Vector2(27, 58), new Vector2(37, 58), new Vector2(32, 46) }, new Color32(25, 20, 25, 255));
            c.Rect(18, 14, 46, 19, c.Accent);                                   // belt
            if (fam >= 2) for (int y = 24; y < 40; y += 6) for (int x = 20; x < 46; x += 6) c.Circle(x + (y % 12 == 0 ? 3 : 0), y, 2.2f, c.Light);   // scales
        }

        static void Legs(Cv c, int fam)
        {
            c.Poly(new[] { new Vector2(16, 58), new Vector2(48, 58), new Vector2(50, 40), new Vector2(42, 4), new Vector2(34, 4), new Vector2(32, 34), new Vector2(30, 4), new Vector2(22, 4), new Vector2(14, 40) }, c.Main);
            c.Rect(16, 52, 48, 58, c.Accent);
            if (fam >= 3) c.Rect(30, 8, 34, 46, c.Accent);
        }

        static void Glove(Cv c)
        {
            c.Rect(18, 6, 44, 28, c.Main);                                      // cuff
            c.Rect(18, 24, 48, 44, c.Main);                                     // palm
            for (int i = 0; i < 4; i++) c.Rect(18 + i * 8, 42, 23 + i * 8, 56 - (i == 1 || i == 2 ? 0 : 4), c.Main);
            c.Poly(new[] { new Vector2(46, 28), new Vector2(58, 40), new Vector2(54, 46), new Vector2(44, 36) }, c.Main);
            c.Rect(18, 8, 44, 14, c.Accent);
        }

        static void Boot(Cv c)
        {
            c.Poly(new[] { new Vector2(18, 58), new Vector2(40, 58), new Vector2(40, 26), new Vector2(58, 18), new Vector2(58, 6), new Vector2(14, 6), new Vector2(14, 22) }, c.Main);
            c.Rect(14, 6, 58, 10, c.Dark);
            c.Rect(18, 50, 40, 56, c.Accent);
        }

        static void Shield(Cv c, int fam)
        {
            bool round = fam != 0;
            if (round) c.Circle(32, 32, 26, c.Main); else c.Poly(new[] { new Vector2(20, 4), new Vector2(44, 4), new Vector2(46, 58), new Vector2(18, 58) }, c.Main);
            if (round) { c.Ring(32, 32, 20, 23, c.Accent); c.Circle(32, 32, 7, c.Light); c.Circle(32, 32, 3, c.Dark); }
            else { for (int i = 0; i < 5; i++) c.Rect(20, 10 + i * 10, 44, 14 + i * 10, i % 2 == 0 ? c.Accent : c.Light); }
        }

        static void RingIcon(Cv c)
        {
            c.Ring(32, 28, 14, 21, C(0.92f, 0.76f, 0.3f));
            c.Poly(new[] { new Vector2(32, 58), new Vector2(40, 48), new Vector2(32, 40), new Vector2(24, 48) }, c.Accent.r > 150 ? C(0.9f, 0.2f, 0.25f) : C(0.3f, 0.85f, 0.9f));
        }

        static void Amulet(Cv c)
        {
            c.Line(12, 60, 32, 36, 2.5f, C(0.85f, 0.7f, 0.3f)); c.Line(52, 60, 32, 36, 2.5f, C(0.85f, 0.7f, 0.3f));
            c.Circle(32, 24, 15, C(0.92f, 0.76f, 0.3f)); c.Circle(32, 24, 8, c.Accent.r > 150 ? C(0.9f, 0.25f, 0.2f) : C(0.3f, 0.85f, 0.9f));
        }

        static void Weapon(Cv c, int wt, int fam)
        {
            Color32 steel = C(0.78f, 0.82f, 0.88f), wood = C(0.45f, 0.3f, 0.16f), gold = C(0.92f, 0.76f, 0.3f);
            switch (wt)
            {
                case 0: // knife
                    c.Poly(new[] { new Vector2(30, 24), new Vector2(40, 24), new Vector2(44, 40), new Vector2(34, 60), new Vector2(30, 44) }, steel);
                    c.Rect(24, 20, 46, 25, gold); c.Rect(30, 6, 38, 20, wood); break;
                case 1: // sword
                    c.Poly(new[] { new Vector2(29, 22), new Vector2(37, 22), new Vector2(36, 58), new Vector2(33, 63), new Vector2(30, 58) }, steel);
                    c.Rect(20, 18, 46, 23, gold); c.Rect(30, 4, 36, 18, wood); c.Circle(33, 4, 3, gold); break;
                case 2: // bow
                    for (int i = 0; i < 16; i++) { float a0 = Mathf.Lerp(-70f, 70f, i / 16f) * Mathf.Deg2Rad, a1 = Mathf.Lerp(-70f, 70f, (i + 1) / 16f) * Mathf.Deg2Rad; c.Line(22 + Mathf.Cos(a0) * 22, 32 + Mathf.Sin(a0) * 26, 22 + Mathf.Cos(a1) * 22, 32 + Mathf.Sin(a1) * 26, 4, wood); }
                    c.Line(22 + Mathf.Cos(1.22f) * 22, 32 + Mathf.Sin(1.22f) * 26, 22 + Mathf.Cos(1.22f) * 22, 32 - Mathf.Sin(1.22f) * 26, 1.5f, C(0.95f, 0.92f, 0.8f)); break;
                case 3: // gun
                    c.Rect(8, 30, 56, 40, steel); c.Rect(8, 26, 24, 44, wood); c.Rect(30, 14, 38, 30, wood); c.Rect(46, 40, 52, 44, gold); break;
                case 4: // mace
                    c.Rect(30, 4, 36, 42, wood); c.Circle(33, 46, 13, steel);
                    for (int i = 0; i < 8; i++) { float a = i * 45f * Mathf.Deg2Rad; c.Line(33 + Mathf.Cos(a) * 11, 46 + Mathf.Sin(a) * 11, 33 + Mathf.Cos(a) * 18, 46 + Mathf.Sin(a) * 18, 4, gold); } break;
                case 5: // staff
                    c.Rect(30, 4, 35, 46, wood); c.Ring(32, 52, 5, 9, gold); c.Circle(32, 52, 5, c.Accent.r > 150 ? C(1f, 0.55f, 0.15f) : C(0.3f, 0.9f, 0.9f)); break;
                case 6: // spear
                    c.Rect(30, 4, 35, 46, wood); c.Poly(new[] { new Vector2(32, 62), new Vector2(40, 44), new Vector2(32, 38), new Vector2(24, 44) }, steel);
                    for (int i = 0; i < 5; i++) c.Line(32, 40, 26 + i * 3, 30, 2, C(0.78f, 0.1f, 0.12f)); break;
                default: // special: a bladed disc / a fan
                    if (fam % 2 == 1) { c.Ring(32, 32, 13, 22, steel); c.Ring(32, 32, 6, 9, gold); for (int i = 0; i < 8; i++) { float a = i * 45f * Mathf.Deg2Rad; c.Line(32 + Mathf.Cos(a) * 20, 32 + Mathf.Sin(a) * 20, 32 + Mathf.Cos(a) * 28, 32 + Mathf.Sin(a) * 28, 3, steel); } }
                    else { for (int i = -3; i <= 3; i++) { float a = (90f + i * 17f) * Mathf.Deg2Rad; c.Line(32, 8, 32 + Mathf.Cos(a) * 46, 8 + Mathf.Sin(a) * 46, 4, i % 2 == 0 ? steel : C(0.9f, 0.45f, 0.2f)); } c.Circle(32, 8, 5, wood); }
                    break;
            }
        }
    }
}
