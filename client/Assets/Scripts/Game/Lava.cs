using UnityEngine;

namespace Lemurian
{
    /// Molten rock: a dark basalt crust split by a network of glowing veins, scrolled and pulsed so the flow reads as
    /// liquid from a distance instead of a flat emissive disc.
    public static class LavaKit
    {
        static Texture2D _alb, _emi;

        /// Ridged value noise: near 1 where the noise crosses its middle, so the high values form continuous lines
        /// (cracks) rather than blobs.
        static float Ridged(float u, float v, int cells, float sharp)
        {
            float n = WaterKit.VNoise(u, v, cells);
            return Mathf.Pow(1f - Mathf.Abs(n * 2f - 1f), sharp);
        }

        static void Build()
        {
            if (_alb != null) return;
            const int n = 256;
            _alb = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "LavaAlbedo" };
            _emi = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "LavaEmission" };
            var a = new Color32[n * n]; var e = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = x / (float)n, v = y / (float)n;
                    float heat = Ridged(u, v, 5, 9f) * 0.62f + Ridged(u, v, 13, 6f) * 0.28f + Ridged(u, v, 29, 4f) * 0.12f;
                    float vein = Mathf.SmoothStep(0.22f, 0.74f, heat);
                    float grit = WaterKit.VNoise(u, v, 41) * 0.05f;
                    var crust = new Color(0.10f + grit, 0.075f + grit, 0.075f + grit);
                    var hot = Color.Lerp(new Color(0.55f, 0.10f, 0.02f), new Color(1f, 0.62f, 0.12f), vein);
                    var c = Color.Lerp(crust, hot, vein);
                    a[y * n + x] = c;
                    // Emission is the vein only, so the crust stays black under the sun and the cracks glow.
                    byte g = (byte)(Mathf.Clamp01(vein) * 255f);
                    e[y * n + x] = new Color32(g, g, g, 255);
                }
            _alb.SetPixels32(a); _alb.Apply(true);
            _emi.SetPixels32(e); _emi.Apply(true);
        }

        /// Glowing lava surface; `tiles` is how often the crack pattern repeats across the mesh's UV square.
        public static Material Make(float tiles = 6f)
        {
            Build();
            var m = new Material(Art.Lit());
            m.SetColor("_BaseColor", new Color(0.14f, 0.10f, 0.09f));
            m.SetTexture("_BaseMap", _alb);
            m.SetTextureScale("_BaseMap", new Vector2(tiles, tiles));
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.5f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", new Color(4.2f, 1.45f, 0.36f));
            m.SetTexture("_EmissionMap", _emi);
            m.SetTextureScale("_EmissionMap", new Vector2(tiles, tiles));
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            return m;
        }
    }

    /// Scrolls the lava cracks and breathes the emission, so the crust drifts over the melt.
    public sealed class LavaFlow : MonoBehaviour
    {
        public float Tiles = 6f;
        public float Speed = 0.012f;
        Renderer _r; MaterialPropertyBlock _b; Vector2 _o;

        void Awake() { _r = GetComponent<Renderer>(); _b = new MaterialPropertyBlock(); }

        void Update()
        {
            _o += new Vector2(0.7f, 0.45f) * Speed * Time.deltaTime;
            var st = new Vector4(Tiles, Tiles, _o.x, _o.y);
            float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * 1.7f);
            _r.GetPropertyBlock(_b);
            _b.SetVector("_BaseMap_ST", st);
            _b.SetVector("_EmissionMap_ST", st);
            _b.SetColor("_EmissionColor", new Color(4.2f * pulse, 1.45f * pulse, 0.36f * pulse));
            _r.SetPropertyBlock(_b);
        }
    }
}
