using System.Collections.Generic;
using UnityEngine;

namespace Lemurian
{
    /// Ambient particle life: embers lifting off the crater, fireflies blinking over the glass orchard.
    /// All procedural, like the rest of the art — a soft dot texture and looping particle systems.
    public static class Ambience
    {
        static Material _dot;

        /// The shared soft-dot add material, for anything that wants a glowing mote texture (stars, sparkles).
        public static Material GlowMaterial { get { return Dot(); } }

        static readonly Dictionary<Color32, Material> Tints = new Dictionary<Color32, Material>();

        /// A glow material tinted once per colour. The tint cannot ride a property block: URP's SRP batcher keeps
        /// `_Color` in the per-material buffer, so a block is ignored and every spark renders white.
        public static Material GlowTinted(Color c)
        {
            var k = (Color32)c;
            Material m;
            if (Tints.TryGetValue(k, out m)) return m;
            m = new Material(Dot()) { color = new Color(k.r / 255f, k.g / 255f, k.b / 255f, 1f) };
            Tints[k] = m;
            return m;
        }

        static Material Dot()
        {
            if (_dot != null) return _dot;
            var sh = Shader.Find("Lemurian/GlowAdd");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            if (sh == null) sh = Shader.Find("Unlit/Color");
            // A soft round falloff, so a particle reads as a glowing mote rather than a square spark.
            var tex = new Texture2D(32, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "GlowDot" };
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    float r = Mathf.Sqrt((x - 15.5f) * (x - 15.5f) + (y - 15.5f) * (y - 15.5f)) / 15.5f;
                    float a = Mathf.Clamp01(1f - r);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            tex.Apply();
            _dot = new Material(sh) { mainTexture = tex };
            return _dot;
        }

        static ParticleSystem Make(Transform parent, Vector3 pos, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var ps = go.AddComponent<ParticleSystem>();
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = Dot();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.duration = 5f;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 400;
            return ps;
        }

        /// Slow embers lifting off molten rock: warm dots that drift, rise and dim.
        public static void Embers(Transform parent, Vector3 pos, float radius, int rate, Color c)
        {
            var ps = Make(parent, pos, "Embers");
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(3.5f, 6.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.08f, 0.35f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.38f);
            main.startColor = c;
            main.gravityModifier = -0.25f; // lift well clear of the melt so embers silhouette against the rim
            var em = ps.emission; em.rateOverTime = rate;
            var sh = ps.shape;
            sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = radius;
            sh.rotation = new Vector3(90f, 0f, 0f); // lay the disc flat on the melt
            var noise = ps.noise;
            noise.enabled = true; noise.strength = 0.5f; noise.frequency = 0.35f; noise.scrollSpeed = 0.25f; noise.damping = true;
            Fade(ps, c);
        }

        /// Fireflies: tiny motes that wander and blink over the orchard, brightest against dusk.
        public static void Fireflies(Transform parent, Vector3 pos, float radius, int rate, Color c)
        {
            var ps = Make(parent, pos, "Fireflies");
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.04f, 0.25f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.13f, 0.26f);
            main.startColor = c;
            main.gravityModifier = -0.01f;
            var em = ps.emission; em.rateOverTime = rate;
            var sh = ps.shape;
            sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = radius;
            var noise = ps.noise;
            noise.enabled = true; noise.strength = 0.35f; noise.frequency = 0.25f; noise.scrollSpeed = 0.15f; noise.damping = true;
            // A slow blink: the alpha dips and returns twice over each mote's life.
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.Lerp(c, Color.white, 0.45f), 0f), new GradientColorKey(c, 0.5f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0.15f, 0.3f), new GradientAlphaKey(0.9f, 0.45f),
                        new GradientAlphaKey(0.1f, 0.65f), new GradientAlphaKey(0.85f, 0.8f), new GradientAlphaKey(0f, 1f) });
            var col = ps.colorOverLifetime; col.enabled = true; col.color = grad;
        }

        static void Fade(ParticleSystem ps, Color c)
        {
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.Lerp(c, Color.white, 0.5f), 0f), new GradientColorKey(c, 0.25f), new GradientColorKey(c * 0.6f, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            var col = ps.colorOverLifetime; col.enabled = true; col.color = grad;
            var sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.2f, 1f), new Keyframe(1f, 0.35f)));
        }
    }
}
