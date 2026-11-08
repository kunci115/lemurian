using UnityEngine;

namespace Lemurian
{
    /// Drives the Lemurian/HeightFog full-screen pass (URP FullScreenPassRendererFeature on Lemurian_Renderer).
    /// DayNight writes the horizon colour every frame so the mist matches the sky it sits against; the ash zone
    /// keeps one fixed dust palette. All values are shader globals, so the pass material is never touched.
    public static class HeightFog
    {
        static readonly int ColId = Shader.PropertyToID("_LemFogColor");
        static readonly int ParamsId = Shader.PropertyToID("_LemFogParams");
        static readonly int SunId = Shader.PropertyToID("_LemFogSunDir");
        static bool _off;

        /// The creator stage is a lit turntable, not a place: fog there only muddies the preview.
        public static void SetEnabled(bool on) { _off = !on; }

        public static void Tick(Color horizon, float day, Vector3 sunDir, bool ash = false)
        {
            if (_off) { Shader.SetGlobalVector(ParamsId, Vector4.zero); return; }
            var c = horizon.linear;
            c.a = ash ? 0.42f : Mathf.Lerp(0.20f, 0.34f, day);
            Shader.SetGlobalVector(ColId, c);
            // x: ground mist density, y: height it sits at, z: falloff metres, w: thin distance haze.
            Shader.SetGlobalVector(ParamsId, ash
                ? new Vector4(0.008f, 2f, 18f, 0.0009f)
                : new Vector4(0.007f, 0.5f, 11f, 0.0007f));
            Shader.SetGlobalVector(SunId, new Vector4(sunDir.x, sunDir.y, sunDir.z, day));
        }
    }
}
