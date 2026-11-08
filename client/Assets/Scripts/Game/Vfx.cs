using System.Collections.Generic;
using UnityEngine;

namespace Lemurian
{
    /// Short-lived visual effects: bolts, sparks, expanding rings and impact flashes. All procedural.
    public sealed class Vfx : MonoBehaviour
    {
        sealed class Beam { public LineRenderer Lr; public float Born, Life; public Color C; }
        sealed class Spark { public Transform T; public Vector3 V; public float Born, Life, Size, G; }
        sealed class Ring { public LineRenderer Lr; public Transform T; public float Born, Life, Max; public Material M; public Color C; }
        sealed class Flash { public Light L; public float Born, Life, Peak; }

        readonly List<Beam> _beams = new List<Beam>();
        readonly List<Spark> _sparks = new List<Spark>();
        readonly List<Ring> _rings = new List<Ring>();
        readonly List<Flash> _flashes = new List<Flash>();
        Material _line, _lineGlow;

        public static Vfx Create() { return new GameObject("Vfx").AddComponent<Vfx>(); }

        void Awake()
        {
            var sh = Shader.Find("Sprites/Default");
            _line = sh != null ? new Material(sh) : null;
            // Rings are light, not paint: additive on an untextured (white) line reads as a shockwave rim.
            var gs = Shader.Find("Lemurian/GlowAdd");
            if (gs != null) _lineGlow = new Material(gs) { mainTexture = Texture2D.whiteTexture };
        }

        /// A jagged bolt from a to b: a soft wide stroke with a bright white core, so a heal or a beam reads as an
        /// energy arc rather than a straight ruler line.
        public void Zap(Vector3 from, Vector3 to, Color c, float width = 0.09f, float life = 0.14f)
        {
            var d = to - from;
            int n = Mathf.Clamp(Mathf.RoundToInt(d.magnitude * 0.45f) + 2, 2, 10);
            var pts = new Vector3[n];
            float jitter = 0.06f + d.magnitude * 0.012f;
            for (int i = 0; i < n; i++)
            {
                float f = i / (float)(n - 1);
                var p = Vector3.Lerp(from, to, f);
                if (i > 0 && i < n - 1) p += Random.insideUnitSphere * jitter;
                pts[i] = p;
            }
            Bolt(pts, c, width, life);
            Bolt(pts, Color.Lerp(c, Color.white, 0.8f), width * 0.32f, life);
        }

        void Bolt(Vector3[] pts, Color c, float width, float life)
        {
            var g = new GameObject("Beam");
            g.transform.SetParent(transform, false);
            var lr = g.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = pts.Length;
            lr.SetPositions(pts);
            lr.startWidth = width; lr.endWidth = width * 0.5f;
            // The curve is in metres, not a multiplier of the width: key it to the width or the bolt becomes a sail.
            lr.widthCurve = new AnimationCurve(new Keyframe(0f, width), new Keyframe(1f, width * 0.35f));
            if (_line != null) lr.sharedMaterial = _line;
            lr.startColor = c; lr.endColor = c;
            lr.numCapVertices = 2;
            _beams.Add(new Beam { Lr = lr, Born = Time.time, Life = life, C = c });
        }

        public void Burst(Vector3 at, Color c, int n = 10, float speed = 4f)
        {
            // Additive billboard motes, not lit boxes: a spark is light leaving the impact. Materials are cached per colour.
            var m = Ambience.GlowTinted(c);
            for (int i = 0; i < n; i++)
            {
                var g = new GameObject("Spark");
                g.transform.SetParent(transform, false);
                g.transform.position = at;
                g.AddComponent<MeshFilter>().sharedMesh = MoteMesh();
                g.AddComponent<MeshRenderer>().sharedMaterial = m;
                var v = Random.onUnitSphere; v.y = Mathf.Abs(v.y) + 0.3f;
                _sparks.Add(new Spark { T = g.transform, V = v * speed * Random.Range(0.5f, 1f), Born = Time.time, Life = Random.Range(0.35f, 0.7f), Size = Random.Range(0.12f, 0.26f) });
            }
        }

        /// A low kick of dust where a boot lands: the same motes as a spark, but slow, short-lived and tinted to the
        /// ground, so the step reads as disturbed earth rather than light leaving an impact.
        public void Dust(Vector3 at, Color c, int n = 5)
        {
            var m = Ambience.GlowTinted(c);
            for (int i = 0; i < n; i++)
            {
                var g = new GameObject("Dust");
                g.transform.SetParent(transform, false);
                g.transform.position = at + new Vector3(Random.Range(-0.14f, 0.14f), 0.1f, Random.Range(-0.14f, 0.14f));
                g.AddComponent<MeshFilter>().sharedMesh = MoteMesh();
                g.AddComponent<MeshRenderer>().sharedMaterial = m;
                var v = new Vector3(Random.Range(-0.55f, 0.55f), Random.Range(0.12f, 0.4f), Random.Range(-0.55f, 0.55f));
                _sparks.Add(new Spark { T = g.transform, V = v, Born = Time.time, Life = Random.Range(0.32f, 0.6f), Size = Random.Range(0.14f, 0.26f), G = 1.1f });
            }
        }

        static Mesh _mote;

        /// Unit quad centred on the origin, full 0..1 UVs so the glow texture reads as a soft round mote.
        static Mesh MoteMesh()
        {
            if (_mote != null) return _mote;
            _mote = new Mesh { name = "Mote" };
            _mote.SetVertices(new List<Vector3> { new Vector3(-0.5f, -0.5f, 0), new Vector3(-0.5f, 0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(0.5f, -0.5f, 0) });
            _mote.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) });
            // GlowAdd multiplies by the vertex colour; a mesh without a COLOR stream reads as black there.
            _mote.SetColors(new List<Color> { Color.white, Color.white, Color.white, Color.white });
            _mote.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            _mote.RecalculateBounds();
            return _mote;
        }

        public void RingPulse(Vector3 at, Color c, float max = 4f, float life = 0.8f)
        {
            // A looped line of light travelling outward, not a filled disc: a shockwave is a rim.
            var g = new GameObject("Ring");
            g.transform.SetParent(transform, false);
            g.transform.position = at + Vector3.up * 0.05f;
            var lr = g.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            const int n = 48;
            lr.positionCount = n;
            var pts = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                float a = i / (float)n * Mathf.PI * 2f;
                pts[i] = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            }
            lr.SetPositions(pts);
            lr.numCapVertices = 2;
            lr.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 1f);
            lr.widthMultiplier = 0.16f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var m = _lineGlow != null ? new Material(_lineGlow) : _line != null ? new Material(_line) : Art.Ghost(c);
            m.color = c;
            lr.sharedMaterial = m;
            lr.startColor = c; lr.endColor = c;
            _rings.Add(new Ring { Lr = lr, T = g.transform, Born = Time.time, Life = life, Max = max, M = m, C = c });
        }

        /// A short point-light pop at an impact, faded over its life so the ground and walls catch the colour.
        public void FlashAt(Vector3 at, Color c, float intensity = 2.5f, float life = 0.15f, float range = 7f)
        {
            var g = new GameObject("Flash");
            g.transform.SetParent(transform, false);
            g.transform.position = at;
            var l = g.AddComponent<Light>();
            l.type = LightType.Point; l.color = c; l.range = range; l.shadows = LightShadows.None; l.intensity = intensity;
            _flashes.Add(new Flash { L = l, Born = Time.time, Life = life, Peak = intensity });
        }

        void Update()
        {
            float now = Time.time;
            for (int i = _beams.Count - 1; i >= 0; i--)
            {
                var b = _beams[i];
                float k = (now - b.Born) / b.Life;
                if (k >= 1f) { Destroy(b.Lr.gameObject); _beams.RemoveAt(i); continue; }
                var c = b.C; c.a = 1f - k;
                b.Lr.startColor = c; b.Lr.endColor = c;
            }
            for (int i = _sparks.Count - 1; i >= 0; i--)
            {
                var s = _sparks[i];
                float k = (now - s.Born) / s.Life;
                if (k >= 1f || s.T == null) { if (s.T != null) Destroy(s.T.gameObject); _sparks.RemoveAt(i); continue; }
                // Sparks fall like metal; dust (G set) barely sinks while it spreads, so it hangs instead of raining.
                s.V += Vector3.down * (s.G > 0f ? s.G : 9f) * Time.deltaTime;
                s.T.position += s.V * Time.deltaTime;
                var cam = Camera.main;
                if (cam != null) s.T.rotation = cam.transform.rotation;
                float k2 = 1f - k;
                s.T.localScale = Vector3.one * (s.Size * (0.25f + 0.75f * k2));
            }
            for (int i = _rings.Count - 1; i >= 0; i--)
            {
                var r = _rings[i];
                float k = (now - r.Born) / r.Life;
                if (k >= 1f || r.T == null) { if (r.T != null) Destroy(r.T.gameObject); _rings.RemoveAt(i); continue; }
                float s = Mathf.Lerp(0.2f, r.Max, 1f - (1f - k) * (1f - k));
                r.T.localScale = new Vector3(s, 1f, s);
                var c = r.C; c.a = (1f - k) * 0.85f;
                r.M.color = c;
                if (r.Lr != null) { r.Lr.startColor = c; r.Lr.endColor = c; }
            }
            for (int i = _flashes.Count - 1; i >= 0; i--)
            {
                var f = _flashes[i];
                float k = (now - f.Born) / f.Life;
                if (k >= 1f || f.L == null) { if (f.L != null) Destroy(f.L.gameObject); _flashes.RemoveAt(i); continue; }
                f.L.intensity = f.Peak * (1f - k) * (1f - k);
            }
        }
    }
}
