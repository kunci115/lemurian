using UnityEngine;

namespace Lemurian
{
    /// Auto-potion macro window [Y]: for HP, FP and Energy a switch and a threshold; below it a potion of that kind is used by itself.
    public static partial class Hud
    {
        static readonly string[] AutoNames = { "HP", "FP", "Energy" };
        static readonly Color[] AutoCols = { new Color(0.85f, 0.25f, 0.25f), new Color(0.3f, 0.55f, 0.95f), new Color(0.62f, 0.85f, 0.25f) };

        static void AutoPanel(GameBootstrap g)
        {
            var s = g.S;
            if (!s.ShowAuto) return;
            var r = new Rect(_w * 0.5f - 190, 150, 380, 262);
            _panels.Add(r);
            Frame(r, Panel, Edge, 2f);
            Text(new Rect(r.x + 16, r.y + 10, 300, 24), "Auto potions  [Y]", 18, GoldText, TextAnchor.UpperLeft, true);
            Text(new Rect(r.x + 16, r.y + 36, r.width - 32, 34), "When a value falls under the line, the best potion of that kind in your bags is used by itself (one try every 4 seconds).", 11, Dim, TextAnchor.UpperLeft, false, true);
            bool changed = false;
            for (int k = 0; k < 3; k++)
            {
                float y = r.y + 82 + k * 54;
                var sw = new Rect(r.x + 16, y, 54, 26);
                Fill(sw, s.AutoOn[k] ? new Color(0.25f, 0.55f, 0.3f, 0.95f) : new Color(0.16f, 0.17f, 0.2f, 0.95f));
                Text(sw, s.AutoOn[k] ? "ON" : "OFF", 13, Color.white, TextAnchor.MiddleCenter, true);
                if (GUI.Button(sw, GUIContent.none, GUIStyle.none)) { s.AutoOn[k] = !s.AutoOn[k]; changed = true; }
                Text(new Rect(r.x + 80, y, 70, 26), AutoNames[k], 15, AutoCols[k], TextAnchor.MiddleLeft, true);
                float v = GUI.HorizontalSlider(new Rect(r.x + 150, y + 9, 140, 14), s.AutoPct[k], 5f, 95f);
                int nv = Mathf.RoundToInt(v / 5f) * 5;
                if (nv != s.AutoPct[k]) { s.AutoPct[k] = nv; changed = true; }
                Text(new Rect(r.x + 296, y, 60, 26), s.AutoPct[k] + "%", 15, Color.white, TextAnchor.MiddleLeft, true);
                int have = g.PotionCount(k);
                Text(new Rect(r.x + 80, y + 24, 270, 18), "potions in bags: " + have + (have == 0 && s.AutoOn[k] ? "   (none: nothing will be used)" : ""), 11, have == 0 ? new Color(1f, 0.6f, 0.5f) : Dim);
            }
            if (changed) g.SaveAuto();
            if (GUI.Button(new Rect(r.xMax - 32, r.y + 6, 24, 24), "x", _btnS ?? GUI.skin.button)) s.ShowAuto = false;
        }
    }
}
