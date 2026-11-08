using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lemurian
{
    /// Procedural art helpers: materials and primitive shapes. No imported assets are needed.
    public static class Art
    {
        static Shader _lit, _glass;
        static readonly Dictionary<string, Material> Cache = new Dictionary<string, Material>();

        // Palette: bronze and gilt crystal (Atlantean), jungle green, lagoon teal, ember (Garudhar).
        public static readonly Color Stone = new Color(0.60f, 0.55f, 0.46f);
        public static readonly Color DarkStone = new Color(0.30f, 0.28f, 0.27f);
        public static readonly Color Bronze = new Color(0.69f, 0.48f, 0.23f);
        public static readonly Color Gold = new Color(0.95f, 0.78f, 0.30f);
        public static readonly Color Crystal = new Color(0.25f, 0.88f, 0.82f);
        public static readonly Color Violet = new Color(0.62f, 0.25f, 0.85f);
        public static readonly Color Leaf = new Color(0.20f, 0.46f, 0.24f);
        public static readonly Color Grass = new Color(0.32f, 0.52f, 0.30f);
        public static readonly Color Sand = new Color(0.82f, 0.74f, 0.54f);
        public static readonly Color Water = new Color(0.10f, 0.45f, 0.52f);
        public static readonly Color Wood = new Color(0.42f, 0.28f, 0.16f);
        public static readonly Color Cloth = new Color(0.86f, 0.80f, 0.66f);
        public static readonly Color Skin = new Color(0.78f, 0.58f, 0.42f);

        public static Shader Lit()
        {
            if (_lit != null) return _lit;
            if (GraphicsSettings.currentRenderPipeline != null) _lit = Shader.Find("Universal Render Pipeline/Lit");
            if (_lit == null) _lit = Shader.Find("Standard");
            if (_lit == null) _lit = Shader.Find("Unlit/Color");
            return _lit;
        }

        static Shader Glass()
        {
            if (_glass != null) return _glass;
            _glass = Shader.Find("Sprites/Default");
            if (_glass == null) _glass = Shader.Find("Unlit/Color");
            return _glass;
        }

        static string Key(Color c, float e, float s, bool glass)
        {
            return ((Color32)c).r + "," + ((Color32)c).g + "," + ((Color32)c).b + "," + ((Color32)c).a + "|" + e.ToString("0.0") + "|" + s.ToString("0.00") + "|" + glass;
        }

        public static Material Mat(Color c, float emission = 0f, float smooth = 0.15f)
        {
            string k = Key(c, emission, smooth, false);
            if (Cache.TryGetValue(k, out var cached)) return cached;
            var m = new Material(Lit());
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smooth);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            if (emission > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", c * emission);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            Cache[k] = m;
            return m;
        }

        /// Polished metal: plate armor, blades, trims.
        public static Material Metal(Color c, float smooth = 0.6f, float metallic = 0.75f)
        {
            string k = "metal:" + Key(c, 0, smooth, false) + metallic.ToString("0.00");
            if (Cache.TryGetValue(k, out var cached)) return cached;
            var m = new Material(Lit());
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            Cache[k] = m;
            return m;
        }

        /// Translucent unlit colour (glass domes, water films, sails).
        public static Material Ghost(Color c)
        {
            string k = Key(c, 0, 0, true);
            if (Cache.TryGetValue(k, out var cached)) return cached;
            var m = new Material(Glass());
            m.color = c;
            Cache[k] = m;
            return m;
        }

        public static GameObject Prim(PrimitiveType t, Transform parent, Vector3 pos, Vector3 scale, Material m, Vector3 euler = default)
        {
            var g = GameObject.CreatePrimitive(t);
            var col = g.GetComponent<Collider>();
            if (col != null)
            {
                // EditMode tests build art outside play mode, where Destroy is an error and only DestroyImmediate works.
                if (Application.isPlaying) Object.Destroy(col); else Object.DestroyImmediate(col);
            }
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localScale = scale;
            g.transform.localEulerAngles = euler;
            g.GetComponent<Renderer>().sharedMaterial = m;
            return g;
        }

        /// A box whose UVs are in world meters (one texture repeat per `TileMeters`), so stretched slabs still tile correctly.
        public const float TileMeters = 3f;

        public static GameObject Cube(Transform parent, Vector3 pos, Vector3 size, Material m, Vector3 euler = default)
        {
            var g = new GameObject("Box");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localEulerAngles = euler;
            g.AddComponent<MeshFilter>().sharedMesh = BoxMesh(size, TileMeters);
            g.AddComponent<MeshRenderer>().sharedMaterial = m;
            return g;
        }

        static readonly Vector3[] FaceN = { Vector3.forward, Vector3.back, Vector3.right, Vector3.left, Vector3.up, Vector3.down };
        static readonly Vector3[] FaceU = { Vector3.right, Vector3.left, Vector3.back, Vector3.forward, Vector3.right, Vector3.right };
        static readonly Vector3[] FaceV = { Vector3.up, Vector3.up, Vector3.up, Vector3.up, Vector3.back, Vector3.forward };

        public static Mesh BoxMesh(Vector3 size, float tile)
        {
            var half = size * 0.5f;
            var verts = new Vector3[24]; var norms = new Vector3[24]; var uvs = new Vector2[24]; var tris = new int[36];
            for (int f = 0; f < 6; f++)
            {
                Vector3 n = FaceN[f], u = FaceU[f], v = FaceV[f];
                float hu = Mathf.Abs(Vector3.Dot(u, half)), hv = Mathf.Abs(Vector3.Dot(v, half));
                Vector3 c = Vector3.Scale(n, half);
                int b = f * 4;
                verts[b] = c - u * hu - v * hv; verts[b + 1] = c + u * hu - v * hv; verts[b + 2] = c + u * hu + v * hv; verts[b + 3] = c - u * hu + v * hv;
                uvs[b] = Vector2.zero; uvs[b + 1] = new Vector2(2f * hu / tile, 0f); uvs[b + 2] = new Vector2(2f * hu / tile, 2f * hv / tile); uvs[b + 3] = new Vector2(0f, 2f * hv / tile);
                for (int i = 0; i < 4; i++) norms[b + i] = n;
                int t = f * 6;
                tris[t] = b; tris[t + 1] = b + 1; tris[t + 2] = b + 2; tris[t + 3] = b; tris[t + 4] = b + 2; tris[t + 5] = b + 3;
            }
            var mesh = new Mesh { name = "Box" };
            mesh.vertices = verts; mesh.normals = norms; mesh.uv = uvs; mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// A PBR material from Resources/Tex/<id>_d.jpg (+ _n.jpg), tinted.
        public static Material Textured(string id, Color tint, float smooth = 0.08f)
        {
            string k = "tex:" + id + Key(tint, 0, smooth, false);
            if (Cache.TryGetValue(k, out var cached)) return cached;
            var m = new Material(Lit());
            var d = Resources.Load<Texture2D>("Tex/" + id + "_d");
            var n = Resources.Load<Texture2D>("Tex/" + id + "_n");
            if (m.HasProperty("_BaseMap") && d != null) m.SetTexture("_BaseMap", d);
            if (m.HasProperty("_MainTex") && d != null) m.SetTexture("_MainTex", d);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
            if (m.HasProperty("_Color")) m.SetColor("_Color", tint);
            if (n != null && m.HasProperty("_BumpMap")) { m.SetTexture("_BumpMap", n); m.EnableKeyword("_NORMALMAP"); }
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            Cache[k] = m;
            return m;
        }
        public static GameObject Ball(Transform p, Vector3 pos, Vector3 s, Material m) { return Prim(PrimitiveType.Sphere, p, pos, s, m); }
        public static GameObject Cyl(Transform p, Vector3 pos, Vector3 s, Material m, Vector3 e = default) { return Prim(PrimitiveType.Cylinder, p, pos, s, m, e); }
        public static GameObject Caps(Transform p, Vector3 pos, Vector3 s, Material m, Vector3 e = default) { return Prim(PrimitiveType.Capsule, p, pos, s, m, e); }

        /// Four-sided pyramid with flat faces: roofs (joglo, meru), tents, spires.
        public static GameObject Pyramid(Transform parent, Vector3 pos, float w, float d, float h, Material m, float yaw = 0f)
        {
            var g = new GameObject("Pyramid");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localEulerAngles = new Vector3(0, yaw, 0);
            float x = w * 0.5f, z = d * 0.5f;
            var a = new Vector3(-x, 0, -z); var b = new Vector3(x, 0, -z); var c = new Vector3(x, 0, z); var e = new Vector3(-x, 0, z);
            var top = new Vector3(0, h, 0);
            var v = new List<Vector3> { a, top, b, b, top, c, c, top, e, e, top, a, a, b, c, e, a, c };
            var t = new List<int>();
            for (int i = 0; i < v.Count; i++) t.Add(i);
            var mesh = new Mesh { name = "Pyramid" };
            mesh.SetVertices(v);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            g.AddComponent<MeshRenderer>().sharedMaterial = m;
            return g;
        }

        public static Light PointLight(Transform parent, Vector3 pos, Color c, float range, float intensity)
        {
            var g = new GameObject("Light");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            var l = g.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = c;
            l.range = range;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
            return l;
        }

        public static Vector3 W(float x, float y, float h = 0f) { return new Vector3(x, h, y); } // server (x,y) -> Unity (x,_,z)
    }

    /// Small ambient motion for glowing things: bob, spin, pulse light and emission scale.
    public sealed class Ambient : MonoBehaviour
    {
        public float Spin;       // degrees per second around Y
        public float BobAmp;     // meters
        public float BobSpeed = 1.5f;
        public float PulseAmp;   // scale pulse fraction
        public float BendAmp;    // degrees of sway, on the pulse's beat; the tilt walks a small circle, not a single axis
        public float Phase = -1f; // pulse phase; < 0 picks a random one, set it to share a beat with another part
        public Light Glow; public float GlowBase = 1f, GlowAmp = 0.3f;
        Vector3 _p0, _s0; Quaternion _r0; float _t0;

        void Start()
        {
            _p0 = transform.localPosition; _s0 = transform.localScale; _r0 = transform.localRotation;
            _t0 = Phase >= 0f ? Phase : Random.value * 6.28f;
        }
        void Update()
        {
            float t = Time.time + _t0;
            if (Spin != 0f) transform.Rotate(0f, Spin * Time.deltaTime, 0f, Space.Self);
            if (BobAmp != 0f) transform.localPosition = _p0 + Vector3.up * (Mathf.Sin(t * BobSpeed) * BobAmp);
            if (PulseAmp != 0f) transform.localScale = _s0 * (1f + Mathf.Sin(t * 2.2f) * PulseAmp);
            if (BendAmp != 0f)
            {
                // Tilt walks a small circle rather than rocking on one axis, so a ring of parts stirs instead of
                // all nodding the same way.
                float a = t * 2.2f;
                transform.localRotation = _r0 * Quaternion.Euler(Mathf.Sin(a) * BendAmp, 0f, Mathf.Cos(a) * BendAmp * 0.7f);
            }
            if (Glow != null) Glow.intensity = GlowBase + Mathf.Sin(t * 2.7f) * GlowAmp;
        }
    }
}
