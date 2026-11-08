using UnityEngine;

namespace Lemurian
{
    /// Slow day-night cycle for the Kemuning coast: sun arc, warm dusk, dim blue night (never pitch black).
    public sealed class DayNight : MonoBehaviour
    {
        public const float CycleSeconds = 720f;
        public float Phase = 0.12f;            // 0..1; 0.25 = noon, 0.75 = midnight
        public bool Frozen;
        /// 0 (night) .. 1 (day): unlit materials (VRoid bodies) multiply their colour by this so they follow the light.
        public static float Day = 1f;
        float _nextProbe;
        Light _sun; Material _sky; Color _fogDay; Material _starMat; Material _lagoon; Color _lagoonBase; Transform _stars; Light _moon;

        public static DayNight Attach(Light sun)
        {
            var d = sun.gameObject.AddComponent<DayNight>();
            d._sun = sun;
            d._fogDay = RenderSettings.fogColor;
            var t = System.Environment.GetEnvironmentVariable("LEMURIAN_TIME");
            if (!string.IsNullOrEmpty(t) && float.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var p)) { d.Phase = p; d.Frozen = true; }
            d.BuildStars();
            // Moonlight: the sun drops below the horizon at night and the skybox alone left the zone unreadable
            // (owner: "kalo lg gelap gakliatan mapnya"). A cool, weak directional light keeps silhouettes and the
            // ground plain legible without pretending it is day.
            var moonGo = new GameObject("Moon");
            var moon = moonGo.AddComponent<Light>();
            moon.type = LightType.Directional; moon.color = new Color(0.55f, 0.68f, 1f);
            moon.intensity = 0f; moon.shadows = LightShadows.None;
            moonGo.transform.rotation = Quaternion.Euler(52f, 208f, 0f);
            d._moon = moon;
            return d;
        }

        void BuildStars()
        {
            // Soft dots, not white quads: a star is a point of light, and the shared glow material already has the falloff.
            _starMat = new Material(Ambience.GlowMaterial) { color = new Color(1f, 1f, 0.95f, 0f) };
            var g = new GameObject("Stars"); _stars = g.transform;
            var rng = new System.Random(31);
            var verts = new System.Collections.Generic.List<Vector3>(); var tris = new System.Collections.Generic.List<int>();
            var uvs = new System.Collections.Generic.List<Vector2>();
            for (int i = 0; i < 260; i++)
            {
                var dir = new Vector3((float)rng.NextDouble() * 2 - 1, (float)rng.NextDouble() * 0.9f + 0.05f, (float)rng.NextDouble() * 2 - 1).normalized;
                // A star must cover a couple of pixels or the round glow texture averages down to a square:
                // at 280 m a 0.12 m quad is a third of a pixel. 0.45-1.5 m reads as a soft point at 720p and up.
                float sz = 0.45f + (float)rng.NextDouble() * 1.05f;
                var c = dir * 280f; var rot = Quaternion.LookRotation(-dir);
                int b = verts.Count;
                verts.Add(c + rot * new Vector3(-sz, -sz, 0)); verts.Add(c + rot * new Vector3(-sz, sz, 0));
                verts.Add(c + rot * new Vector3(sz, sz, 0)); verts.Add(c + rot * new Vector3(sz, -sz, 0));
                uvs.Add(new Vector2(0, 0)); uvs.Add(new Vector2(0, 1)); uvs.Add(new Vector2(1, 1)); uvs.Add(new Vector2(1, 0));
                tris.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
            }
            var m = new Mesh { name = "Stars", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(verts); m.SetUVs(0, uvs); m.SetTriangles(tris, 0); m.RecalculateBounds();
            g.AddComponent<MeshFilter>().sharedMesh = m;
            var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = _starMat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void Update()
        {
            if (_sky == null) _sky = RenderSettings.skybox;
            if (!Frozen) Phase = Mathf.Repeat(Phase + Time.deltaTime / CycleSeconds, 1f);
            float elev = Mathf.Sin(Phase * Mathf.PI * 2f) * 58f;
            _sun.transform.rotation = Quaternion.Euler(elev, -35f + Phase * 40f, 0f);
            float day = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-8f, 16f, elev));
            Day = day;
            float warm = 1f - Mathf.Clamp01(elev / 28f);                         // low sun = orange
            _sun.color = Color.Lerp(new Color(1f, 0.93f, 0.80f), new Color(1f, 0.55f, 0.28f), warm * Mathf.Clamp01(day * 2f));
            _sun.intensity = 1.25f * Mathf.Clamp01(Mathf.InverseLerp(-2f, 14f, elev));
            _sun.shadows = elev > 2f ? LightShadows.Soft : LightShadows.None;
            RenderSettings.sun = _sun;
            // The sky is the reflection source for metal armor and water: refresh the ambient probe every few seconds as the sun moves.
            RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = Mathf.Lerp(0.5f, 1f, day);
            if (Time.time >= _nextProbe) { _nextProbe = Time.time + 4f; DynamicGI.UpdateEnvironment(); }
            // Night ambient was a dark skybox (0.5 intensity) and the ground vanished; a flat blue-grey floor keeps
            // shapes readable, and the moon adds direction on top.
            if (day < 0.55f)
            {
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = Color.Lerp(new Color(0.22f, 0.27f, 0.38f), new Color(0.48f, 0.52f, 0.58f), day / 0.55f);
            }
            else RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Skybox;
            RenderSettings.ambientIntensity = Mathf.Lerp(0.9f, 0.95f, day);
            if (_moon != null) _moon.intensity = 0.34f * Mathf.Clamp01(1f - day * 1.25f);
            if (_lagoon == null)
            {
                var lg = GameObject.Find("Lagoon");
                if (lg != null) { _lagoon = lg.GetComponent<Renderer>().sharedMaterial; _lagoonBase = _lagoon.color; }
            }
            if (_lagoon != null) { var c = _lagoonBase * Mathf.Lerp(0.3f, 1f, day); c.a = _lagoonBase.a; _lagoon.color = c; }
            if (_stars != null)
            {
                var cam = Camera.main; if (cam != null) _stars.position = cam.transform.position;
                _starMat.color = new Color(1f, 1f, 0.95f, Mathf.Clamp01(1f - day * 1.6f) * 0.9f);
            }
            var night = new Color(0.10f, 0.14f, 0.23f);
            var dusk = new Color(0.78f, 0.52f, 0.42f);
            var fog = Color.Lerp(night, _fogDay, day);
            var wave = warm * day * (1f - Mathf.Clamp01(elev / 40f)) * 0.7f;
            var fogCol = Color.Lerp(fog, dusk * 0.8f, wave);

            // Sky palette: night, day and dusk keys blended by sun elevation. The horizon is also the fog colour's
            // anchor, so distant terrain dissolves into the same band it sits against instead of a separate haze.
            var zenNight = new Color(0.015f, 0.022f, 0.055f);
            var horNight = new Color(0.055f, 0.085f, 0.15f);
            var gndNight = new Color(0.02f, 0.025f, 0.04f);
            var zenDay = new Color(0.24f, 0.47f, 0.78f);
            var horDay = new Color(0.68f, 0.83f, 0.88f);
            var gndDay = new Color(0.36f, 0.46f, 0.47f);
            var zenDusk = new Color(0.16f, 0.20f, 0.42f);
            var horDusk = new Color(0.95f, 0.52f, 0.32f);
            var gndDusk = new Color(0.22f, 0.17f, 0.18f);
            float duskW = Mathf.Clamp01(1f - Mathf.Abs(elev) / 16f);
            var zen = Color.Lerp(Color.Lerp(zenNight, zenDay, day), zenDusk, duskW);
            var hor = Color.Lerp(Color.Lerp(horNight, horDay, day), horDusk, duskW);
            var gnd = Color.Lerp(Color.Lerp(gndNight, gndDay, day), gndDusk, duskW);
            RenderSettings.fogColor = Color.Lerp(fogCol, hor, 0.5f);
            HeightFog.Tick(Color.Lerp(fogCol, hor, 0.5f), day, -_sun.transform.forward);

            if (_sky != null && _sky.HasProperty("_Night"))
            {
                _sky.SetColor("_Zenith", zen);
                _sky.SetColor("_Horizon", hor);
                _sky.SetColor("_Ground", gnd);
                _sky.SetColor("_SunColor", _sun.color);
                _sky.SetVector("_SunDir", -_sun.transform.forward);
                if (_moon != null) _sky.SetVector("_MoonDir", -_moon.transform.forward);
                var tint = Color.Lerp(Color.Lerp(new Color(0.30f, 0.36f, 0.52f), Color.white, day), new Color(1f, 0.75f, 0.60f), duskW * day);
                _sky.SetColor("_CloudTint", tint);
                _sky.SetFloat("_Clouds", Mathf.Lerp(0.18f, 0.35f, day));
                _sky.SetFloat("_Night", Mathf.Clamp01(1f - day));
                // Drift: the two cloud layers slide at different speeds so the sky never reads as a still image.
                float t = Time.time;
                _sky.SetVector("_CloudDrift", new Vector4(t * 0.004f, t * 0.0012f, t * 0.007f, t * 0.0021f));
                _sky.SetFloat("_Exposure", Mathf.Lerp(0.9f, 1f, day));
            }
            else if (_sky != null) _sky.SetFloat("_Exposure", Mathf.Lerp(0.55f, 1.1f, day));
        }
    }
}
