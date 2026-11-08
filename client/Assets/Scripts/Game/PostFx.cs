using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Lemurian
{
    /// Cinematic look: HDR bloom for crystals and fire, ACES tone mapping, grading per zone, gentle vignette, procedural sky.
    public static class PostFx
    {
        public static void Apply(Camera cam, bool ash)
        {
            if (cam == null) return;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            data.renderShadows = true;
            cam.allowHDR = true;

            var go = new GameObject("PostFx");
            var vol = go.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 10;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            vol.sharedProfile = profile;

            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.0f);
            bloom.intensity.Override(ash ? 0.55f : 0.5f);
            bloom.scatter.Override(0.68f);
            bloom.tint.Override(ash ? new Color(1f, 0.85f, 0.7f) : new Color(0.85f, 1f, 1f));

            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);

            var grade = profile.Add<ColorAdjustments>(true);
            // Tuned for the Linear color space: the same numbers authored under Gamma read flat and hazy once the
            // project converts, so the grade carries more contrast and saturation and sits a touch darker.
            grade.postExposure.Override(ash ? 0.08f : -0.18f);
            grade.contrast.Override(ash ? 20f : 18f);
            grade.saturation.Override(ash ? 12f : 26f);
            grade.colorFilter.Override(ash ? new Color(1f, 0.93f, 0.88f) : new Color(0.98f, 1f, 1f));

            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.26f);
            vig.smoothness.Override(0.55f);

            var smh = profile.Add<ShadowsMidtonesHighlights>(true);
            smh.shadows.Override(ash ? new Vector4(0.95f, 0.85f, 1.05f, 0f) : new Vector4(0.9f, 1.0f, 1.05f, 0f));
            smh.highlights.Override(ash ? new Vector4(1.1f, 0.98f, 0.9f, 0f) : new Vector4(1.04f, 1.02f, 0.96f, 0f));
        }

        /// Custom gradient sky with cloud layers, stars and a sun/moon disc; falls back to Unity's procedural sky.
        /// DayNight drives the colours every frame, so the horizon carries the zone's palette instead of one tint.
        public static void Sky(bool ash)
        {
            var sh = Shader.Find("Skybox/LemurianSky");
            if (sh == null) sh = Shader.Find("Skybox/Procedural");
            if (sh == null) return;
            var m = new Material(sh) { name = "LemurianSky" };
            if (sh.name == "Skybox/LemurianSky")
            {
                m.SetColor("_Zenith", new Color(0.24f, 0.47f, 0.78f));
                m.SetColor("_Horizon", ash ? new Color(0.62f, 0.50f, 0.50f) : new Color(0.68f, 0.83f, 0.88f));
                m.SetColor("_Ground", ash ? new Color(0.20f, 0.16f, 0.16f) : new Color(0.36f, 0.46f, 0.47f));
                m.SetColor("_SunColor", new Color(1f, 0.93f, 0.80f));
                m.SetColor("_CloudTint", Color.white);
                m.SetFloat("_SunSize", ash ? 0.006f : 0.0035f);
                m.SetFloat("_Clouds", ash ? 0.55f : 0.35f);
                m.SetFloat("_Night", 0f);
                m.SetFloat("_Exposure", 1f);
            }
            else
            {
                m.SetFloat("_SunSize", ash ? 0.07f : 0.05f);
                m.SetFloat("_SunSizeConvergence", 5f);
                m.SetFloat("_AtmosphereThickness", ash ? 1.9f : 1.05f);
                m.SetColor("_SkyTint", ash ? new Color(0.72f, 0.42f, 0.34f) : new Color(0.45f, 0.62f, 0.78f));
                m.SetColor("_GroundColor", ash ? new Color(0.20f, 0.14f, 0.13f) : new Color(0.40f, 0.52f, 0.52f));
                m.SetFloat("_Exposure", ash ? 1.0f : 1.1f);
            }
            RenderSettings.skybox = m;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Skybox;
            RenderSettings.ambientIntensity = ash ? 1.05f : 0.95f;
            RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Skybox;
            var cam = Camera.main;
            if (cam != null) cam.clearFlags = CameraClearFlags.Skybox;
            DynamicGI.UpdateEnvironment();
        }
    }
}
