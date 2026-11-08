using System.Collections.Generic;
using UnityEngine;

namespace Lemurian
{
    /// Procedural water: tileable ripple albedo + normal map, scrolled in two directions so the surface flows.
    public static class WaterKit
    {
        const int N = 256;
        static Texture2D _alb, _nrm, _foam;

        static float Height(float u, float v)
        {
            // Sum of tileable sines at integer frequencies, so the texture wraps.
            float h = 0f;
            h += Mathf.Sin((u * 3 + v * 2) * Mathf.PI * 2) * 0.5f;
            h += Mathf.Sin((u * -4 + v * 5) * Mathf.PI * 2 + 1.3f) * 0.35f;
            h += Mathf.Sin((u * 7 + v * -6) * Mathf.PI * 2 + 2.1f) * 0.2f;
            return h;
        }

        static void Build()
        {
            if (_alb != null) return;
            _alb = new Texture2D(N, N, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "WaterAlbedo" };
            _nrm = new Texture2D(N, N, TextureFormat.RGBA32, true, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "WaterNormal" };
            var a = new Color32[N * N]; var n = new Color32[N * N];
            float e = 1f / N;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = x / (float)N, v = y / (float)N;
                    float h = Height(u, v);
                    // No painted crest lines: at the plane's tile scale they landed near the pixel grid, and the
                    // glossy material turned them into white glitter across the whole bay instead of wave crests.
                    float k = Mathf.Clamp01(0.5f + h * 0.18f);
                    var deep = new Color(0.05f, 0.30f, 0.40f);
                    var shallow = new Color(0.12f, 0.52f, 0.58f);
                    var c = Color.Lerp(deep, shallow, k);
                    a[y * N + x] = c;
                    float dx = (Height(u + e, v) - Height(u - e, v)) * 0.5f * 3f;
                    float dy = (Height(u, v + e) - Height(u, v - e)) * 0.5f * 3f;
                    var nv = new Vector3(-dx, -dy, 1f).normalized;
                    n[y * N + x] = new Color32((byte)((nv.x * 0.5f + 0.5f) * 255), (byte)((nv.y * 0.5f + 0.5f) * 255), (byte)((nv.z * 0.5f + 0.5f) * 255), 255);
                }
            _alb.SetPixels32(a); _alb.Apply(true);
            _nrm.SetPixels32(n); _nrm.Apply(true);
        }

        /// Opaque water surface for a big plane; `metersPerTile` sets the ripple scale.
        public static Material Surface(float metersPerTile)
        {
            Build();
            // Smoothness stays well under glass: at 0.92 the ripple normals produced pixel-sized specular sparks over
            // the whole bay once ACES clipped them (owner: the ground looked like white static). 0.74 keeps the sun
            // path and sky sheen, and a weaker bump scale stops the sparks.
            var m = new Material(Art.Metal(new Color(0.30f, 0.44f, 0.48f), 0.74f, 0.05f));
            if (m.HasProperty("_BaseMap")) { m.SetTexture("_BaseMap", _alb); m.SetTextureScale("_BaseMap", Vector2.one); }
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", _alb);
            if (m.HasProperty("_BumpMap")) { m.SetTexture("_BumpMap", _nrm); m.EnableKeyword("_NORMALMAP"); }
            if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", 0.45f);
            return m;
        }

        /// Tileable value noise (period `cells` lattice points across the tile), so the foam texture wraps without a seam.
        static float Hash(int x, int y, int cells)
        {
            x = ((x % cells) + cells) % cells;
            y = ((y % cells) + cells) % cells;
            int h = x * 374761393 + y * 668265263;
            h = (h ^ (h >> 13)) * 1274126177;
            return ((h ^ (h >> 16)) & 0xffff) / 65535f;
        }

        public static float VNoise(float u, float v, int cells)
        {
            float x = u * cells, y = v * cells;
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float a = Hash(x0, y0, cells), b = Hash(x0 + 1, y0, cells);
            float c = Hash(x0, y0 + 1, cells), d = Hash(x0 + 1, y0 + 1, cells);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        static Texture2D FoamTex()
        {
            if (_foam != null) return _foam;
            const int n = 128;
            _foam = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "WaterFoam" };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = x / (float)n, v = y / (float)n;
                    // Blobs of foam, not lines: three octaves of value noise, thresholded so the tile keeps open water
                    // between the patches instead of reading as a repeating pattern.
                    float f = VNoise(u, v, 6) * 0.4f + VNoise(u, v, 13) * 0.35f + VNoise(u, v, 27) * 0.25f;
                    px[y * n + x] = new Color(0.97f, 0.99f, 1f, f);
                }
            _foam.SetPixels32(px); _foam.Apply(true);
            return _foam;
        }

        static Material FoamMaterial()
        {
            // Alpha-cut opaque, not translucent: white foam blended over the sun's glare on a calm sea at a glancing
            // angle is nearly invisible, so the lace is cut out of flat white instead and reads from the shore.
            var sh = Shader.Find("Lemurian/SurfFoam");
            var m = new Material(sh != null ? sh : Shader.Find("Universal Render Pipeline/Unlit"));
            m.SetColor("_Color", Color.white);
            m.SetTexture("_MainTex", FoamTex());
            return m;
        }

        /// Where the ground meets the sea: a ribbon of foam over the band of seabed within `band` metres of the
        /// waterline, brightest at the line and fading out into the shallows. Built by walking a grid and keeping the
        /// cells whose corners straddle the waterline, so it follows every bay of the coast without hand-placed props.
        public static GameObject Surf(Transform parent, float waterY, float extent = 120f, float cell = 2f)
        {
            const float band = 0.9f;
            float y = waterY + 0.02f;
            var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var cols = new List<Color32>(); var tris = new List<int>();
            float Wash(float h) => h >= waterY ? 0f : Mathf.Clamp01(1f - (waterY - h) / band);
            for (float z = -extent; z < extent; z += cell)
                for (float x = -extent; x < extent; x += cell)
                {
                    float h00 = Ground.Y(x, z), h10 = Ground.Y(x + cell, z);
                    float h01 = Ground.Y(x, z + cell), h11 = Ground.Y(x + cell, z + cell);
                    float lo = Mathf.Min(Mathf.Min(h00, h10), Mathf.Min(h01, h11));
                    float hi = Mathf.Max(Mathf.Max(h00, h10), Mathf.Max(h01, h11));
                    if (lo >= waterY || hi < waterY - band) continue; // wholly dry or wholly deep: no surf here
                    int i0 = verts.Count;
                    verts.Add(new Vector3(x, y, z)); verts.Add(new Vector3(x + cell, y, z));
                    verts.Add(new Vector3(x + cell, y, z + cell)); verts.Add(new Vector3(x, y, z + cell));
                    uvs.Add(new Vector2(x / 4f, z / 4f)); uvs.Add(new Vector2((x + cell) / 4f, z / 4f));
                    uvs.Add(new Vector2((x + cell) / 4f, (z + cell) / 4f)); uvs.Add(new Vector2(x / 4f, (z + cell) / 4f));
                    cols.Add(new Color32(255, 255, 255, (byte)(Wash(h00) * 255f)));
                    cols.Add(new Color32(255, 255, 255, (byte)(Wash(h10) * 255f)));
                    cols.Add(new Color32(255, 255, 255, (byte)(Wash(h11) * 255f)));
                    cols.Add(new Color32(255, 255, 255, (byte)(Wash(h01) * 255f)));
                    // Clockwise seen from above, so the quads face the sky (URP Unlit culls the back face).
                    tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 1);
                    tris.Add(i0); tris.Add(i0 + 3); tris.Add(i0 + 2);
                }
            if (verts.Count == 0) return null;
            var g = new GameObject("Surf");
            g.transform.SetParent(parent, false);
            var mesh = new Mesh { name = "SurfMesh" };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetColors(cols); mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = FoamMaterial();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var f = g.AddComponent<WaterFlow>();
            f.Dir = new Vector2(1f, 0.35f); f.Speed = 0.12f; // surf runs ashore faster than the swell itself
            return g;
        }

        /// A horizontal quad of `size` meters whose UVs tile every `metersPerTile`, flowing along `dir`.
        public static GameObject Plane(Transform parent, Vector3 pos, float size, float metersPerTile, Vector2 dir, float speed, Material m)
        {
            var g = new GameObject("Water");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            var mesh = new Mesh { name = "WaterPlane" };
            float h = size * 0.5f, t = size / metersPerTile;
            mesh.vertices = new[] { new Vector3(-h, 0, -h), new Vector3(-h, 0, h), new Vector3(h, 0, h), new Vector3(h, 0, -h) };
            mesh.uv = new[] { new Vector2(0, 0), new Vector2(0, t), new Vector2(t, t), new Vector2(t, 0) };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.tangents = new[] { new Vector4(1, 0, 0, 1), new Vector4(1, 0, 0, 1), new Vector4(1, 0, 0, 1), new Vector4(1, 0, 0, 1) };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var f = g.AddComponent<WaterFlow>();
            f.Dir = dir; f.Speed = speed;
            return g;
        }
    }

    /// Scrolls the water texture; the offset is shared per material instance.
    public sealed class WaterFlow : MonoBehaviour
    {
        public Vector2 Dir = new Vector2(1, 0.4f); public float Speed = 0.02f;
        Renderer _r; MaterialPropertyBlock _b; Vector2 _o;
        void Awake() { _r = GetComponent<Renderer>(); _b = new MaterialPropertyBlock(); }
        void Update()
        {
            _o += Dir * Speed * Time.deltaTime;
            _r.GetPropertyBlock(_b);
            var st = new Vector4(1, 1, _o.x, _o.y);
            _b.SetVector("_BaseMap_ST", st);
            _b.SetVector("_BumpMap_ST", st);
            _b.SetVector("_MainTex_ST", st); // foam rides the same flow
            _r.SetPropertyBlock(_b);
        }
    }
}
