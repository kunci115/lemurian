using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lemurian
{
    /// Procedural sound: no audio files. Short synthesized clips generated once at startup.
    public sealed class Sfx : MonoBehaviour
    {
        const int Rate = 44100;
        AudioSource _one, _amb, _hum;
        readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();
        System.Random _rng = new System.Random(9);

        public static Sfx Create()
        {
            var g = new GameObject("Sfx");
            var s = g.AddComponent<Sfx>();
            s.Init();
            return s;
        }

        float Noise() { return (float)(_rng.NextDouble() * 2 - 1); }

        AudioClip Make(string name, float dur, Func<float, float> f, bool loop = false)
        {
            int n = (int)(Rate * dur);
            var d = new float[n];
            for (int i = 0; i < n; i++) d[i] = Mathf.Clamp(f(i / (float)Rate), -1f, 1f);
            var c = AudioClip.Create(name, n, 1, Rate, false);
            c.SetData(d, 0);
            _clips[name] = c;
            return c;
        }

        static float Env(float t, float dur, float attack = 0.005f) { return Mathf.Clamp01(t / attack) * Mathf.Pow(Mathf.Clamp01(1f - t / dur), 2f); }

        void Init()
        {
            _one = gameObject.AddComponent<AudioSource>();
            _one.spatialBlend = 0f;
            // Rail Pulse: a falling electric zap.
            Make("zap", 0.22f, t => Mathf.Sin(2 * Mathf.PI * (1500f * t - 3500f * t * t)) * 0.5f * Env(t, 0.22f) + Noise() * 0.08f * Env(t, 0.22f));
            // Piercing Beam: a longer, thicker sweep.
            Make("beam", 0.45f, t => (Mathf.Sin(2 * Mathf.PI * (700f * t - 800f * t * t)) + 0.5f * Mathf.Sin(2 * Mathf.PI * 120f * t)) * 0.45f * Env(t, 0.45f));
            Make("hit", 0.12f, t => Noise() * 0.5f * Env(t, 0.12f) * Mathf.Sin(2 * Mathf.PI * 180f * t + 1f));
            Make("hurt", 0.25f, t => (Mathf.Sin(2 * Mathf.PI * 90f * t) * 0.6f + Noise() * 0.2f) * Env(t, 0.25f));
            Make("kill", 0.28f, t => Mathf.Sin(2 * Mathf.PI * (600f - 900f * t) * t) * 0.5f * Env(t, 0.28f));
            Make("overclock", 0.7f, t => Mathf.Sin(2 * Mathf.PI * (200f + 900f * t) * t) * 0.4f * Env(t, 0.7f));
            Make("jamu", 0.5f, t => (Mathf.Sin(2 * Mathf.PI * 520f * t) * Mathf.Exp(-t * 6f) + Mathf.Sin(2 * Mathf.PI * 780f * t) * Mathf.Exp(-t * 9f)) * 0.4f);
            Make("accept", 0.55f, t => (t < 0.18f ? Mathf.Sin(2 * Mathf.PI * 523f * t) : Mathf.Sin(2 * Mathf.PI * 784f * t)) * 0.4f * Env(t, 0.55f));
            Make("complete", 1.0f, t =>
            {
                float f = t < 0.2f ? 523f : t < 0.4f ? 659f : t < 0.6f ? 784f : 1046f;
                return Mathf.Sin(2 * Mathf.PI * f * t) * 0.4f * Env(t, 1.0f);
            });
            Make("level", 1.2f, t =>
            {
                float f = t < 0.15f ? 392f : t < 0.3f ? 494f : t < 0.45f ? 587f : 784f;
                return (Mathf.Sin(2 * Mathf.PI * f * t) + 0.3f * Mathf.Sin(2 * Mathf.PI * f * 2f * t)) * 0.35f * Env(t, 1.2f);
            });
            Make("loot", 0.3f, t => Mathf.Sin(2 * Mathf.PI * (900f + 1400f * t) * t) * 0.35f * Env(t, 0.3f));
            Make("step", 0.09f, t => (Noise() * 0.5f + Mathf.Sin(2 * Mathf.PI * 120f * t)) * 0.3f * Env(t, 0.09f, 0.002f));
            // Footsteps by surface: a boot sounds different on sand, grass, packed dirt and volcanic cinder.
            Make("step_sand", 0.14f, t => Noise() * 0.26f * Env(t, 0.14f, 0.01f) * (1f - 0.4f * t / 0.14f));
            Make("step_grass", 0.11f, t => (Noise() * 0.22f * (0.6f + 0.4f * Mathf.Sin(2 * Mathf.PI * 900f * t)) + Mathf.Sin(2 * Mathf.PI * 90f * t) * 0.05f) * Env(t, 0.11f, 0.004f));
            Make("step_dirt", 0.12f, t => (Mathf.Sin(2 * Mathf.PI * 95f * t) * 0.22f + Noise() * 0.12f) * Env(t, 0.12f, 0.003f));
            Make("step_ash", 0.15f, t => Noise() * 0.2f * (0.55f + 0.45f * Mathf.Sin(2 * Mathf.PI * 65f * t)) * Env(t, 0.15f, 0.006f));
            Make("click", 0.06f, t => (Mathf.Sin(2 * Mathf.PI * 1400f * t) * 0.35f + Noise() * 0.08f) * Env(t, 0.06f, 0.001f));
            Make("open", 0.12f, t => Mathf.Sin(2 * Mathf.PI * (520f + 700f * t) * t) * 0.22f * Env(t, 0.12f, 0.004f));
            Make("talk", 0.18f, t => Mathf.Sin(2 * Mathf.PI * 330f * t) * 0.25f * Env(t, 0.18f));
            Make("die", 1.4f, t => (Mathf.Sin(2 * Mathf.PI * (260f - 160f * t) * t) * 0.5f + Noise() * 0.05f) * Env(t, 1.4f));
            // Seruni's echo: one long falling tone with a slow shimmer, the sound the sky made.
            Make("echo", 4.0f, t =>
            {
                float f = 440f - 80f * (t / 4f);
                float shimmer = 0.75f + 0.25f * Mathf.Sin(2 * Mathf.PI * 5f * t);
                float fade = Mathf.Clamp01(t / 0.6f) * Mathf.Clamp01((4f - t) / 1.6f);
                return (Mathf.Sin(2 * Mathf.PI * f * t) + 0.4f * Mathf.Sin(2 * Mathf.PI * f * 1.5f * t) + 0.25f * Mathf.Sin(2 * Mathf.PI * f * 0.5f * t)) * 0.28f * shimmer * fade;
            });
            // Per weapon type: a swing or shot with its own character.
            Make("w_knife", 0.14f, t => Noise() * 0.35f * Env(t, 0.14f, 0.002f) * Mathf.Sin(2 * Mathf.PI * 3200f * t + 1f));
            Make("w_sword", 0.5f, t => (Mathf.Sin(2 * Mathf.PI * 1850f * t) * Mathf.Exp(-t * 7f) + Noise() * 0.25f * Env(t, 0.1f, 0.001f)) * 0.4f);
            Make("w_bow", 0.35f, t => (Mathf.Sin(2 * Mathf.PI * (190f - 40f * t) * t) * Mathf.Exp(-t * 14f) + Mathf.Sin(2 * Mathf.PI * 760f * t) * Mathf.Exp(-t * 22f) * 0.4f) * 0.6f);
            Make("w_gun", 0.3f, t => (Noise() * Mathf.Exp(-t * 38f) * 0.9f + Mathf.Sin(2 * Mathf.PI * 70f * t) * Mathf.Exp(-t * 18f)) * 0.7f);
            Make("w_mace", 0.4f, t => (Mathf.Sin(2 * Mathf.PI * (95f - 40f * t) * t) * Mathf.Exp(-t * 11f) + Noise() * Mathf.Exp(-t * 40f) * 0.5f) * 0.8f);
            Make("w_staff", 0.9f, t => (Mathf.Sin(2 * Mathf.PI * 660f * t) + 0.6f * Mathf.Sin(2 * Mathf.PI * 990f * t) + 0.3f * Mathf.Sin(2 * Mathf.PI * 1320f * t)) * Mathf.Exp(-t * 4.5f) * 0.28f);
            Make("w_spear", 0.3f, t => Noise() * 0.4f * Mathf.Sin(Mathf.Clamp01(t / 0.3f) * Mathf.PI) * Mathf.Sin(2 * Mathf.PI * 900f * t));
            Make("w_special", 0.55f, t => (Mathf.Sin(2 * Mathf.PI * (300f - 120f * t) * t) * Mathf.Exp(-t * 8f) + 0.5f * Mathf.Sin(2 * Mathf.PI * 150f * t) * Mathf.Exp(-t * 5f) + Noise() * 0.3f * Env(t, 0.08f, 0.001f)) * 0.65f);
            // Looping beds: sea swell and the reactor hum.
            var amb = Make("waves", 8f, t =>
            {
                float swell = 0.5f + 0.5f * Mathf.Sin(2 * Mathf.PI * t / 8f * 2f);
                return Noise() * 0.12f * swell;
            }, true);
            var hum = Make("hum", 2f, t => (Mathf.Sin(2 * Mathf.PI * 110f * t) + 0.5f * Mathf.Sin(2 * Mathf.PI * 165f * t) + 0.3f * Mathf.Sin(2 * Mathf.PI * 220f * t)) * 0.12f, true);
            _amb = gameObject.AddComponent<AudioSource>();
            _amb.clip = amb; _amb.loop = true; _amb.volume = 0.5f; _amb.spatialBlend = 0f; _amb.Play();
            _hum = gameObject.AddComponent<AudioSource>();
            _hum.clip = hum; _hum.loop = true; _hum.volume = 0f; _hum.spatialBlend = 0f; _hum.Play();
        }

        public void Play(string name, float volume = 1f)
        {
            if (_clips.TryGetValue(name, out var c)) _one.PlayOneShot(c, volume);
        }

        /// The clip a boot makes on a surface. Stone uses the crisp default step.
        public static string Step(Foot f)
        {
            switch (f)
            {
                case Foot.Sand: return "step_sand";
                case Foot.Grass: return "step_grass";
                case Foot.Dirt: return "step_dirt";
                case Foot.Ash: return "step_ash";
                default: return "step";
            }
        }

        /// 0..1: how close the player is to a reactor, scales the hum bed.
        public void SetHum(float v) { if (_hum != null) _hum.volume = Mathf.Clamp01(v) * 0.6f; }
    }
}
