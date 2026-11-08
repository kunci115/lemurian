using System.Collections.Generic;
using UnityEngine;

namespace Lemurian
{
    /// Texture-first armor materials (lesson: detail comes from a painted albedo plus an emission mask, not from geometry).
    /// 512 px generated sheets, one plate per tile: carbon twill or panelled alloy inside, glowing seams on the border.
    /// Sets 1-8 are alloy plates whose tint and seam brightness climb with the set; the Lv 46+ cap (tier 9) is carbon fibre with bright seams.
    public static class Plate
    {
        const int N = 512;
        static readonly Dictionary<string, Material> Cache = new Dictionary<string, Material>();
        static readonly Dictionary<Material, Material> Overlays = new Dictionary<Material, Material>();
        /// The lit seams as an unlit overlay: URP strips the emission variant of the Lit shader from builds, so the glow is drawn by a second, unlit material on the same submesh.
        public static Material Overlay(Material plate) { Material o; return Overlays.TryGetValue(plate, out o) ? o : null; }
        static float Hash(int x, int y) { unchecked { int h = x * 374761393 + y * 668265263; h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xffff) / 65535f; } }

        /// kind: 0 alloy panels, 1 carbon twill. glow: seam colour. baseCol: metal tint.
        public static Material Make(int kind, Color baseCol, Color glow, float smooth, float tilesAround = 3f, float tilesPerMetre = 3f, float glowPower = 3.2f)
        {
            string key = kind + "|" + (Color32)baseCol + "|" + (Color32)glow + "|" + tilesAround + "|" + tilesPerMetre;
            Material mat;
            if (Cache.TryGetValue(key, out mat)) return mat;
            var alb = new Texture2D(N, N, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, anisoLevel = 4, name = "PlateAlbedo" };
            var emi = new Texture2D(N, N, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, anisoLevel = 4, name = "PlateEmission" };
            var a = new Color32[N * N]; var e = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    // distance to the tile border (0 at the edge)
                    int dx = Mathf.Min(x, N - 1 - x), dy = Mathf.Min(y, N - 1 - y);
                    int d = Mathf.Min(dx, dy);
                    float bevel = Mathf.Clamp01(d / 14f);
                    Color c; float seam = 0f;
                    if (kind == 1)
                    {
                        // 2x2 twill, 6 px cells: diagonal bands of light and shadow
                        int cx = x / 6, cy = y / 6;
                        bool over = ((cx + cy) / 2) % 2 == 0;
                        float tone = over ? 0.26f : 0.12f;
                        float fx = (x % 6) / 5f, fy = (y % 6) / 5f;
                        tone *= 0.8f + 0.4f * (over ? fx : fy);
                        tone *= 0.9f + Hash(x, y) * 0.2f;
                        c = new Color(tone * baseCol.r * 3.2f, tone * baseCol.g * 3.2f, tone * baseCol.b * 3.2f);
                    }
                    else
                    {
                        // brushed alloy: horizontal grain, a panel line across the middle and rivets in the corners
                        float grain = 0.86f + 0.14f * Hash(x / 2, y * 7);
                        float mid = Mathf.Abs(y - N / 2) < 2 ? 0.55f : 1f;
                        c = new Color(baseCol.r * grain * mid, baseCol.g * grain * mid, baseCol.b * grain * mid);
                        float rx = Mathf.Min(Mathf.Abs(x - 40), Mathf.Abs(x - (N - 40))), ry = Mathf.Min(Mathf.Abs(y - 40), Mathf.Abs(y - (N - 40)));
                        if (rx * rx + ry * ry < 36f) c *= 1.35f;
                    }
                    c *= 0.55f + 0.45f * bevel;
                    // seams: a glowing channel just inside the border, a thin vertical conduit at one third
                    if (d >= 6 && d < 30) seam = Mathf.Clamp01(1.6f - Mathf.Abs(d - 16f) / 6f);
                    if (kind == 0 && Mathf.Abs(x - N / 3) < 4 && y > 60 && y < N - 60) seam = Mathf.Max(seam, 0.9f);
                    if (kind == 1 && Mathf.Abs((x + y) % 170 - 85) < 4 && d > 50) seam = Mathf.Max(seam, 0.75f);
                    a[y * N + x] = (Color32)new Color(c.r, c.g, c.b, 1f);
                    float s = Mathf.Clamp01(seam);
                    e[y * N + x] = (Color32)new Color(glow.r * s, glow.g * s, glow.b * s, 1f);
                }
            alb.SetPixels32(a); alb.Apply(true); emi.SetPixels32(e); emi.Apply(true);
            var ov = new Texture2D(N, N, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, anisoLevel = 4, name = "PlateSeams" };
            var oc = new Color32[N * N];
            for (int i = 0; i < oc.Length; i++) { float s = Mathf.Max(e[i].r, Mathf.Max(e[i].g, e[i].b)) / 255f; var g = glow; oc[i] = (Color32)new Color(Mathf.Min(1f, g.r * 1.1f + 0.15f * s), Mathf.Min(1f, g.g * 1.1f + 0.15f * s), Mathf.Min(1f, g.b * 1.1f + 0.15f * s), Mathf.Clamp01(s * 1.4f)); }
            ov.SetPixels32(oc); ov.Apply(true);
            mat = new Material(Art.Metal(Color.white, smooth, kind == 1 ? 0.35f : 0.8f));
            if (mat.HasProperty("_BaseMap")) { mat.SetTexture("_BaseMap", alb); mat.SetTextureScale("_BaseMap", new Vector2(tilesAround, tilesPerMetre)); }
            if (mat.HasProperty("_MainTex")) { mat.SetTexture("_MainTex", alb); mat.SetTextureScale("_MainTex", new Vector2(tilesAround, tilesPerMetre)); }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            mat.EnableKeyword("_EMISSION");
            mat.SetTexture("_EmissionMap", emi); mat.SetTextureScale("_EmissionMap", new Vector2(tilesAround, tilesPerMetre));
            mat.SetColor("_EmissionColor", Color.white * glowPower);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            var shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                var om = new Material(shader) { mainTexture = ov, color = Color.white, name = "PlateSeamsOverlay" };
                om.mainTextureScale = new Vector2(tilesAround, tilesPerMetre);
                Overlays[mat] = om;
            }
            Cache[key] = mat;
            return mat;
        }

        /// Family -> material (people and tier decide kind, tint and glow).
        public static Material For(int fam, float tilesAround = 3f, float tilesPerMetre = 3f)
        {
            int tier = Mathf.Clamp(fam / 2, 0, 9);
            Color baseCol = ArmorTech.BaseColor(fam);
            Color glow = ArmorTech.GlowColor(fam);
            // Cloth is a low-tier garment: no metal sheet. Alloy panels carry tiers 1-8; only the cap is carbon twill.
            if (tier == 0) return Make(0, baseCol, glow, 0.8f, tilesAround, tilesPerMetre, 2.4f);
            float power = 2.8f + tier * 0.1f;
            if (tier >= 9) return Make(1, baseCol, glow, 0.55f, tilesAround, tilesPerMetre, power + 0.6f);
            return Make(0, baseCol, glow, Mathf.Lerp(0.8f, 0.6f, tier / 9f), tilesAround, tilesPerMetre, power);
        }
    }

    /// Slow breathing glow on armor seams (grade sheen: an animated alpha flicker, never geometry).
    public sealed class SeamPulse : MonoBehaviour
    {
        public Renderer[] Targets; public Color Glow = Color.white; public float Base = 2.2f, Amp = 0.45f, Speed = 1.6f; float _seed;
        MaterialPropertyBlock _b;
        void Awake() { _seed = Random.value * 6.28f; _b = new MaterialPropertyBlock(); }
        void Update()
        {
            if (Targets == null) return;
            float k = Base * (1f + Amp * Mathf.Sin(Time.time * Speed + _seed)) * Mathf.Lerp(0.55f, 1f, 1f - DayNight.Day * 0.5f);
            foreach (var r in Targets) { if (r == null) continue; r.GetPropertyBlock(_b); _b.SetColor("_EmissionColor", Color.white * k); _b.SetColor("_Color", new Color(1f, 1f, 1f, Mathf.Clamp01(0.7f + 0.3f * Mathf.Sin(Time.time * Speed + _seed)))); r.SetPropertyBlock(_b); }
        }
    }
}
