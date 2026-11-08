using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace Lemurian
{
    /// Data-driven particle effects (lesson: designers edit text, not C#). A `.fx` file in StreamingAssets/Fx:
    ///   fx <name> / num <n> / live_time <s> / shape sphere|circle <r> / gravity x y z / speed min max / start_scale s / start_color r g b
    ///   time <t> then indented `alpha a`, `scale s`, `color r g b` keys. Lines starting with ; are comments.
    public static class FxScript
    {
        sealed class Key { public float T, Alpha = -1f, Scale = -1f; public Color Col; public bool HasCol; }
        sealed class Def
        {
            public int Num = 10; public float Live = 1f, Radius = 0.3f, Smin = 0.5f, Smax = 1.5f, Size = 0.15f; public bool Circle;
            public Vector3 Gravity; public Color Start = Color.white; public List<Key> Keys = new List<Key>();
        }
        static readonly Dictionary<string, Def> Cache = new Dictionary<string, Def>();
        static Material _mat;

        static float F(string s) { float v; float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v); return v; }
        static Color C255(string[] p, int i) { return new Color(F(p[i]) / 255f, F(p[i + 1]) / 255f, F(p[i + 2]) / 255f, 1f); }

        static Def Load(string name)
        {
            Def d;
            if (Cache.TryGetValue(name, out d)) return d;
            var path = Path.Combine(Application.streamingAssetsPath, "Fx", name + ".fx");
            if (!File.Exists(path)) { Cache[name] = null; return null; }
            d = Parse(File.ReadAllText(path));
            Cache[name] = d;
            return d;
        }

        static Def Parse(string text)
        {
            var d = new Def(); Key cur = null;
            foreach (var raw in text.Split('\n'))
            {
                var line = raw; int sc = line.IndexOf(';'); if (sc >= 0) line = line.Substring(0, sc);
                var p = line.Trim().Split(new[] { ' ', '\t', '\r' }, System.StringSplitOptions.RemoveEmptyEntries);
                if (p.Length == 0) continue;
                switch (p[0])
                {
                    case "num": d.Num = Mathf.Clamp((int)F(p[1]), 1, 200); break;
                    case "live_time": d.Live = Mathf.Max(0.1f, F(p[1])); break;
                    case "shape": d.Circle = p[1] == "circle"; d.Radius = p.Length > 2 ? F(p[2]) : 0.3f; break;
                    case "gravity": d.Gravity = new Vector3(F(p[1]), F(p[2]), F(p[3])); break;
                    case "speed": d.Smin = F(p[1]); d.Smax = p.Length > 2 ? F(p[2]) : d.Smin; break;
                    case "start_scale": d.Size = F(p[1]); break;
                    case "start_color": d.Start = C255(p, 1); break;
                    case "time": cur = new Key { T = F(p[1]) }; d.Keys.Add(cur); break;
                    case "alpha": if (cur != null) cur.Alpha = F(p[1]) / 255f; break;
                    case "scale": if (cur != null) cur.Scale = F(p[1]); break;
                    case "color": if (cur != null) { cur.Col = C255(p, 1); cur.HasCol = true; } break;
                }
            }
            d.Keys.Sort((a, b) => a.T.CompareTo(b.T));
            return d;
        }

        static Material Mat()
        {
            if (_mat != null) return _mat;
            var tex = new Texture2D(32, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++) { float r = Mathf.Sqrt((x - 15.5f) * (x - 15.5f) + (y - 15.5f) * (y - 15.5f)) / 15.5f; tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(1f - r) * Mathf.Clamp01(1f - r * 0.4f))); }
            tex.Apply();
            _mat = new Material(Shader.Find("Sprites/Default")) { mainTexture = tex };
            return _mat;
        }

        /// Plays `name` at `at`; unknown names are ignored. Returns false when the script is missing.
        public static bool Play(string name, Vector3 at, Color? tint = null)
        {
            var d = Load(name); if (d == null) return false;
            var go = new GameObject("fx_" + name); go.transform.position = at;
            var ps = go.AddComponent<ParticleSystem>();
            var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = Mat();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.duration = d.Live; main.loop = false; main.startLifetime = d.Live; main.startSpeed = new ParticleSystem.MinMaxCurve(d.Smin, d.Smax);
            main.startSize = d.Size * 2f; main.startColor = tint.HasValue ? tint.Value : d.Start; main.gravityModifier = 0f; main.simulationSpace = ParticleSystemSimulationSpace.World; main.playOnAwake = false;
            var em = ps.emission; em.rateOverTime = 0; em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)d.Num) });
            var sh = ps.shape; sh.enabled = true; sh.shapeType = d.Circle ? ParticleSystemShapeType.Circle : ParticleSystemShapeType.Sphere; sh.radius = d.Radius;
            var fo = ps.forceOverLifetime; fo.enabled = true; fo.space = ParticleSystemSimulationSpace.World; fo.x = d.Gravity.x; fo.y = d.Gravity.y; fo.z = d.Gravity.z;
            // alpha + colour keys -> gradient; scale keys -> size curve
            var ga = new List<GradientAlphaKey>(); var gc = new List<GradientColorKey>(); var curve = new AnimationCurve();
            Color cc = d.Start; float aa = 1f, ss = 1f;
            foreach (var k in d.Keys)
            {
                float t = Mathf.Clamp01(k.T / d.Live);
                if (k.Alpha >= 0f) aa = k.Alpha; if (k.HasCol) cc = k.Col; if (k.Scale >= 0f) ss = k.Scale;
                ga.Add(new GradientAlphaKey(aa, t)); gc.Add(new GradientColorKey(cc, t)); curve.AddKey(t, ss);
            }
            if (ga.Count == 0) { ga.Add(new GradientAlphaKey(1f, 0f)); gc.Add(new GradientColorKey(cc, 0f)); curve.AddKey(0f, 1f); }
            if (ga.Count > 8) { ga.RemoveRange(8, ga.Count - 8); gc.RemoveRange(8, gc.Count - 8); }
            var grad = new Gradient(); grad.SetKeys(gc.ToArray(), ga.ToArray());
            var col = ps.colorOverLifetime; col.enabled = true; col.color = grad;
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, curve);
            ps.Play();
            Object.Destroy(go, d.Live + 1f);
            return true;
        }
    }
}
