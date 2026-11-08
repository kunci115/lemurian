using System.Collections.Generic;
using UnityEngine;

namespace Lemurian
{
    /// Small procedural textures for cloth and metal weaves, so each kingdom's gear reads as a different material.
    public static class Fabric
    {
        const int N = 64;
        static readonly Dictionary<string, Texture2D> Cache = new Dictionary<string, Texture2D>();
        static readonly Dictionary<string, Material> Mats = new Dictionary<string, Material>();

        static float Hash(int x, int y) { unchecked { int h = x * 374761393 + y * 668265263; h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xffff) / 65535f; } }

        static Texture2D Make(string key, System.Func<int, int, Color> f)
        {
            Texture2D t;
            if (Cache.TryGetValue(key, out t)) return t;
            t = new Texture2D(N, N, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, anisoLevel = 4 };
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) t.SetPixel(x, y, f(x, y));
            t.Apply(true);
            t.name = key;
            Cache[key] = t;
            return t;
        }

        /// Plain woven cloth: warp and weft threads with a little noise.
        public static Texture2D Weave(Color a, Color b)
        {
            return Make("weave" + a + b, (x, y) =>
            {
                bool over = ((x / 4) + (y / 4)) % 2 == 0;
                float n = 0.85f + Hash(x, y) * 0.3f;
                var c = over ? a : b;
                float edge = (x % 4 == 0 || y % 4 == 0) ? 0.82f : 1f;
                return new Color(c.r * n * edge, c.g * n * edge, c.b * n * edge, 1f);
            });
        }

        /// Interlocking steel rings: baju rantai (chain mail).
        public static Texture2D Chain(Color metal)
        {
            return Make("chain" + metal, (x, y) =>
            {
                int row = y / 8; int ox = (row % 2) * 4;
                float fx = ((x + ox) % 8) - 3.5f, fy = (y % 8) - 3.5f;
                float d = Mathf.Sqrt(fx * fx + fy * fy);
                float ring = Mathf.Abs(d - 2.9f);
                float lit = Mathf.Clamp01(1f - ring / 1.1f);
                float shade = 0.35f + 0.65f * lit * (0.75f + 0.25f * (fx + fy > 0 ? -1f : 1f) * 0.5f + 0.25f);
                return new Color(metal.r * shade, metal.g * shade, metal.b * shade, 1f);
            });
        }

        /// Songket: gold-thread diamond bands on a coloured ground (Sriwijaya and Palembang tradition).
        public static Texture2D Songket(Color ground, Color gold)
        {
            return Make("songket" + ground + gold, (x, y) =>
            {
                int bx = x % 16, by = y % 16;
                int dx = Mathf.Abs(bx - 8), dy = Mathf.Abs(by - 8);
                bool diamond = dx + dy <= 5 && (dx + dy) % 2 == 1 || (dx + dy == 0);
                bool band = by == 0 || by == 15;
                float n = 0.9f + Hash(x, y) * 0.2f;
                var c = (diamond || band) ? gold : ground;
                return new Color(c.r * n, c.g * n, c.b * n, 1f);
            });
        }

        /// Rattan: diagonal plaited strands (Dayak war helmets).
        public static Texture2D Rattan(Color a, Color b)
        {
            return Make("rattan" + a + b, (x, y) =>
            {
                bool d1 = ((x + y) / 3) % 2 == 0, d2 = ((x - y + 64) / 3) % 2 == 0;
                var c = d1 ^ d2 ? a : b;
                float n = 0.88f + Hash(x, y) * 0.24f;
                return new Color(c.r * n, c.g * n, c.b * n, 1f);
            });
        }

        /// Bark cloth: soft vertical fibres.
        public static Texture2D Bark(Color baseCol)
        {
            return Make("bark" + baseCol, (x, y) =>
            {
                float fib = 0.78f + Hash(x, y / 12) * 0.36f + Hash(x / 2, y) * 0.12f;
                return new Color(baseCol.r * fib, baseCol.g * fib, baseCol.b * fib, 1f);
            });
        }

        /// Tumpal: the row of pointed triangles that borders Nusantara cloth (one row per texture, so tile it to the band height).
        public static Texture2D Tumpal(Color ground, Color accent)
        {
            return Make("tumpal" + ground + accent, (x, y) =>
            {
                int cx = x % 16; float dx = Mathf.Abs(cx - 8f) / 8f;
                float top = 1f - dx;                       // apex at the cell centre, base along the bottom
                float v = y / 64f;
                bool tri = v > 0.12f && v < 0.12f + 0.78f * top;
                bool line = v <= 0.06f || (v > 0.94f);
                float n = 0.92f + Hash(x, y) * 0.16f;
                var c = tri || line ? accent : ground;
                return new Color(c.r * n, c.g * n, c.b * n, 1f);
            });
        }

        /// Two-colour check (poleng, or red-white gula kelapa panels when `big`).
        public static Texture2D Check(Color a, Color b, int cell)
        {
            return Make("check" + a + b + cell, (x, y) => (((x / cell) + (y / cell)) % 2 == 0) ? a : b);
        }

        /// A textured material, cached.
        public static Material Mat(Texture2D tex, Color tint, float smooth = 0.25f, float metallic = 0f, float tiling = 1f)
        {
            string k = tex.name + "|" + tint + smooth + metallic + tiling;
            Material m;
            if (Mats.TryGetValue(k, out m)) return m;
            m = new Material(Art.Metal(Color.white, smooth, metallic));
            if (m.HasProperty("_BaseMap")) { m.SetTexture("_BaseMap", tex); m.SetTextureScale("_BaseMap", new Vector2(tiling, tiling)); }
            if (m.HasProperty("_MainTex")) { m.SetTexture("_MainTex", tex); m.SetTextureScale("_MainTex", new Vector2(tiling, tiling)); }
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
            if (m.HasProperty("_Color")) m.SetColor("_Color", tint);
            Mats[k] = m;
            return m;
        }
    }
}
