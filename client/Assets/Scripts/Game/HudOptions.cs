using UnityEngine;

namespace Lemurian
{
    /// Option window [O] (view distance, texture / shadow / dynamic-light detail, MSAA, FOV, sound). Saved per device.
    public static partial class Hud
    {
        static bool _optInit;
        public static void ApplyOptions()
        {
            var cam = Camera.main;
            float fov = PlayerPrefs.GetFloat("opt_fov", 55f), view = PlayerPrefs.GetFloat("opt_view", 1f);
            int shadow = PlayerPrefs.GetInt("opt_shadow", 2), aa = PlayerPrefs.GetInt("opt_aa", 2);
            QualitySettings.shadowDistance = shadow == 0 ? 0f : shadow == 1 ? 25f : shadow == 2 ? 50f : 90f;
            QualitySettings.antiAliasing = aa == 0 ? 0 : aa == 1 ? 2 : aa == 2 ? 4 : 8;
            AudioListener.volume = PlayerPrefs.GetFloat("opt_vol", 1f);
            if (cam != null) { cam.fieldOfView = fov; cam.farClipPlane = Mathf.Lerp(120f, 600f, view); }
        }

        static void OptionsPanel(GameBootstrap g)
        {
            var s = g.S;
            if (!_optInit) { _optInit = true; ApplyOptions(); }
            var r = new Rect(_w * 0.5f - 210, 130, 420, 400);
            Frame(r, new Color(0.04f, 0.07f, 0.09f, 0.96f), Edge, 2f);
            Text(new Rect(r.x + 22, r.y + 14, r.width - 44, 32), "Options", 26, GoldText, TextAnchor.UpperLeft, true);
            float y = r.y + 62; bool changed = false;
            float Slider(string label, string key, float def, float min, float max, string fmt)
            {
                float v = PlayerPrefs.GetFloat(key, def);
                Text(new Rect(r.x + 22, y, 200, 20), label, 14, Dim);
                Text(new Rect(r.xMax - 122, y, 100, 20), v.ToString(fmt), 14, Color.white, TextAnchor.UpperRight);
                float nv = GUI.HorizontalSlider(new Rect(r.x + 22, y + 24, r.width - 44, 16), v, min, max);
                if (Mathf.Abs(nv - v) > 0.001f) { PlayerPrefs.SetFloat(key, nv); changed = true; }
                y += 56; return nv;
            }
            int Choice(string label, string key, int def, string[] names)
            {
                int v = PlayerPrefs.GetInt(key, def);
                Text(new Rect(r.x + 22, y, 200, 20), label, 14, Dim);
                int nv = Segment(new Rect(r.x + 22, y + 24, r.width - 44, 26), names, v);
                if (nv != v) { PlayerPrefs.SetInt(key, nv); changed = true; }
                y += 62; return nv;
            }
            Slider("View distance", "opt_view", 1f, 0f, 1f, "P0");
            Slider("Field of view", "opt_fov", 55f, 40f, 75f, "0");
            Slider("Volume", "opt_vol", 1f, 0f, 1f, "P0");
            Choice("Shadows", "opt_shadow", 2, new[] { "Off", "Low", "Medium", "High" });
            Choice("Anti-aliasing", "opt_aa", 2, new[] { "Off", "2x", "4x", "8x" });
            if (changed) { PlayerPrefs.Save(); ApplyOptions(); }
            if (Button(new Rect(r.xMax - 112, r.yMax - 40, 90, 28), "Close")) s.ShowOptions = false;
        }
    }
}
