using System.Collections.Generic;
using UnityEngine;

namespace Lemurian
{
    /// Character appearance chosen in the creator: 6 bytes (gender, skin, hair colour, eye colour, height, build).
    /// Skin 1-7, hair 1-12, eyes 1-12, height 1-5, build 1-4. 0 always means "the model's own", so old characters and bots look unchanged.
    public static class Appearance
    {
        public const int Gender = 0, Skin = 1, Hair = 2, Eyes = 3, Height = 4, Build = 5, HairStyle = 6;

        public static readonly string[] SkinNames = { "Porcelain", "Sand", "Honey", "Bronze", "Copper", "Umber", "Ebony" };
        public static readonly string[] HairNames = { "Black", "Dark brown", "Chestnut", "Auburn", "Crimson", "Gold", "Platinum", "Silver", "Teal", "Sea blue", "Violet", "Rose" };
        public static readonly string[] EyeNames = { "Brown", "Amber", "Ember", "Ruby", "Jade", "Lattice teal", "Cyan", "Sky", "Violet", "Steel", "Gold", "Rose" };
        public static readonly string[] HeightNames = { "Short", "Smaller", "Average", "Taller", "Tall" };
        public static readonly string[] HairStyleNames = { "Cropped", "Spiky", "Topknot", "Crest", "Swept", "Shaved" };
        /// The creator's list is one longer: index 0 selects the model's own hair, which is the meaning of byte 0.
        /// The six procedural cuts keep their numbers, so a saved appearance reads the same either way.
        public static readonly string[] HairStyleChoices = { "Own", "Cropped", "Spiky", "Topknot", "Crest", "Swept", "Shaved" };
        public static readonly string[] BuildNames = { "Slim", "Lean", "Sturdy", "Broad" };

        public static readonly Color[] HairColors =
        {
            new Color(0.07f, 0.07f, 0.09f), new Color(0.22f, 0.13f, 0.08f), new Color(0.45f, 0.26f, 0.12f), new Color(0.62f, 0.22f, 0.10f),
            new Color(0.74f, 0.10f, 0.12f), new Color(0.93f, 0.76f, 0.30f), new Color(0.93f, 0.92f, 0.86f), new Color(0.66f, 0.70f, 0.76f),
            new Color(0.16f, 0.70f, 0.68f), new Color(0.20f, 0.42f, 0.86f), new Color(0.55f, 0.30f, 0.78f), new Color(0.90f, 0.45f, 0.62f),
        };
        public static readonly Color[] EyeColors =
        {
            new Color(0.40f, 0.24f, 0.12f), new Color(0.80f, 0.52f, 0.16f), new Color(1.00f, 0.42f, 0.10f), new Color(0.82f, 0.10f, 0.14f),
            new Color(0.24f, 0.66f, 0.38f), new Color(0.18f, 0.80f, 0.74f), new Color(0.30f, 0.82f, 1.00f), new Color(0.46f, 0.64f, 0.95f),
            new Color(0.58f, 0.36f, 0.88f), new Color(0.58f, 0.62f, 0.68f), new Color(0.95f, 0.80f, 0.28f), new Color(0.92f, 0.46f, 0.62f),
        };
        static readonly float[] HeightScale = { 0.93f, 0.965f, 1f, 1.035f, 1.07f };
        static readonly float[] BuildScale = { 0.90f, 0.96f, 1.03f, 1.12f };

        public static Color SkinTint(int idx)   // idx 1..7 -> brightness 1.3 .. 0.6 with a warm bias; ~1.0 at idx 4
        {
            float lum = Mathf.Lerp(1.3f, 0.6f, (idx - 1) / 6f);
            return new Color(lum, lum * 0.97f, lum * 0.93f, 1f);
        }

        public static byte[] Normalise(byte[] a)
        {
            var o = new byte[7];
            if (a != null) for (int i = 0; i < 7 && i < a.Length; i++) o[i] = a[i];
            return o;
        }

        public static bool IsDefault(byte[] a) { a = Normalise(a); for (int i = 1; i < 7; i++) if (a[i] != 0) return false; return true; }

        static readonly Dictionary<Texture, Texture2D> Grey = new Dictionary<Texture, Texture2D>();

        /// Luminance-only copy of a texture, normalised so the average is ~0.85: multiplying it by a colour gives that colour with the original shading.
        static Texture2D Greyscale(Texture src)
        {
            Texture2D hit;
            if (Grey.TryGetValue(src, out hit)) return hit;
            var t = src as Texture2D;
            if (t == null || !t.isReadable) { Grey[src] = null; return null; }
            var px = t.GetPixels32(); double sum = 0; int n = 0;
            var lum = new float[px.Length];
            for (int i = 0; i < px.Length; i++) { lum[i] = (0.299f * px[i].r + 0.587f * px[i].g + 0.114f * px[i].b) / 255f; if (px[i].a > 128) { sum += lum[i]; n++; } }
            float avg = n > 0 ? (float)(sum / n) : 0.5f; float k = 0.85f / Mathf.Max(avg, 0.05f);
            for (int i = 0; i < px.Length; i++) { byte g = (byte)(Mathf.Clamp01(lum[i] * k) * 255f); px[i] = new Color32(g, g, g, px[i].a); }
            var o = new Texture2D(t.width, t.height, TextureFormat.RGBA32, true) { wrapMode = t.wrapMode, filterMode = FilterMode.Bilinear, name = t.name + "_grey" };
            o.SetPixels32(px); o.Apply(true);
            return Grey[src] = o;
        }

        /// Applies the appearance to a freshly built VRM body: per-instance material copies (the loader shares materials between bodies),
        /// tints for skin, hair and iris, and height and build scales on `vis`.
        public static void Apply(Transform modelRoot, Transform vis, byte[] app)
        {
            app = Normalise(app);
            var copies = new Dictionary<Material, Material>();
            foreach (var r in modelRoot.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials; bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i]; if (m == null) continue;
                    string n = m.name;
                    int skin = app[Skin], hair = app[Hair], eye = app[Eyes];
                    bool isSkin = n.Contains("_SKIN") && skin > 0, isHair = n.Contains("_HAIR") && hair > 0, isIris = n.Contains("EyeIris") && eye > 0;
                    if (!isSkin && !isHair && !isIris) continue;
                    Material c;
                    if (!copies.TryGetValue(m, out c))
                    {
                        c = new Material(m);
                        if (isSkin) c.SetColor("_BaseColor", m.GetColor("_BaseColor") * SkinTint(skin));
                        else
                        {
                            var tex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null;
                            var g = tex != null ? Greyscale(tex) : null;
                            if (g != null) c.SetTexture("_BaseMap", g);
                            var col = isHair ? HairColors[hair - 1] : EyeColors[eye - 1];
                            c.SetColor("_BaseColor", new Color(col.r, col.g, col.b, m.GetColor("_BaseColor").a));
                        }
                        copies[m] = c;
                    }
                    mats[i] = c; changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
            float h = app[Height] > 0 ? HeightScale[Mathf.Clamp(app[Height] - 1, 0, 4)] : 1f;
            float b = app[Build] > 0 ? BuildScale[Mathf.Clamp(app[Build] - 1, 0, 3)] : 1f;
            vis.localScale = new Vector3(b * h, h, b * h);
        }
    }
}
