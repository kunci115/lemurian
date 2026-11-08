using Lemurian.Net;
using UnityEngine;

namespace Lemurian
{
    /// Skills window [K]: the base job's six attacks and the specialist kit side by side, each with its rank (seven pips),
    /// exact use counts to the next rank, cost and cooldown. Nothing is hidden: locked rows say what opens them.
    public static partial class Hud
    {
        static void SkillsPanel(GameBootstrap g)
        {
            var s = g.S;
            if (!s.ShowSkills) return;
            float w = Mathf.Min(760f, _w - 40f);
            var r = new Rect(_w * 0.5f - w * 0.5f, 44, w, 590);
            _panels.Add(r);
            Frame(r, Panel, Edge, 2f);
            Text(new Rect(r.x + 16, r.y + 10, 300, 24), "Skills  [K]", 18, GoldText, TextAnchor.UpperLeft, true);
            Text(new Rect(r.x + 16, r.y + 36, r.width - 32, 34), "A skill gains a rank each time you use it on monsters near your level (not grey ones). Each rank adds 12 percent effect and 6 percent cost. Drag a learned skill to a hotbar slot; keys 1-4 and clicks cast.", 11, Dim, TextAnchor.UpperLeft, false, true);

            float colW = (r.width - 36f) * 0.5f;
            float y = r.y + 76;
            Text(new Rect(r.x + 14, y, colW, 18), "Base job", 13, GoldText, TextAnchor.UpperLeft, true);
            Text(new Rect(r.x + 22 + colW, y, colW, 18), "Specialist job", 13, GoldText, TextAnchor.UpperLeft, true);
            y += 22;
            float leftY = y, rightY = y;
            foreach (var sk in g.Hotbar)
            {
                if (sk.Id >= 1000) SkillRow(g, sk, new Rect(r.x + 22 + colW, rightY, colW, 50));
                else SkillRow(g, sk, new Rect(r.x + 14, leftY, colW, 50));
                if (sk.Id >= 1000) rightY += 52; else leftY += 52;
            }
            y = Mathf.Max(leftY, rightY) + 4;

            Fill(new Rect(r.x + 12, y, r.width - 24, 1.5f), Edge);
            Text(new Rect(r.x + 16, y + 6, 300, 20), "Weapon mastery", 14, GoldText, TextAnchor.UpperLeft, true);
            for (int t = 0; t < 8; t++)
            {
                uint pts = t < s.Mastery.Length ? s.Mastery[t] : 0;
                int lv = GameState.MasteryLevel(pts);
                float yy = y + 28 + (t % 4) * 20; float xx = r.x + 16 + (t / 4) * 350;
                Text(new Rect(xx, yy, 62, 16), GameState.WeaponTypes[t], 12, new Color(0.65f, 0.72f, 0.75f), TextAnchor.UpperLeft, true);
                Text(new Rect(xx + 62, yy, 34, 16), "Lv " + lv, 12, Color.white, TextAnchor.UpperLeft, true);
                float into = Mathf.Clamp01((pts - 10f * lv * lv) / (10f * (2 * lv + 1)));
                Bar(new Rect(xx + 100, yy + 4, 100, 8), into, new Color(0.35f, 0.75f, 0.85f));
            }
            if (GUI.Button(new Rect(r.xMax - 32, r.y + 6, 24, 24), "x", _btnS ?? GUI.skin.button)) s.ShowSkills = false;
        }

        /// One compact skill row: icon, name, seven rank pips, and uses / cost / cooldown on the right.
        static void SkillRow(GameBootstrap g, SkillInfo sk, Rect row)
        {
            var s = g.S;
            bool specialist = sk.Id >= 1000;
            bool locked = s.Me.Level < sk.Level || (specialist && s.Me.JobTier < (sk.Level >= 40 ? 3 : 2));
            Fill(row, new Color(0.02f, 0.03f, 0.04f, 0.6f));
            var icon = new Rect(row.x + 4, row.y + 5, 44, 44);
            var prev = GUI.color; GUI.color = locked ? new Color(0.3f, 0.3f, 0.3f, 1f) : Color.white;
            GUI.DrawTexture(icon, Icons.For(sk.Id)); GUI.color = prev;
            // Drag a learned skill onto any hotbar slot (or onto another slot to move it).
            if (!locked && Event.current.type == EventType.MouseDrag && icon.Contains(Mouse()))
            { s.DragSkill = sk.Id; s.DragBarFrom = -1; s.DragBag = -1; s.DragSlot = -1; }
            Text(new Rect(row.x + 54, row.y + 2, row.width - 62, 20), sk.Name, 13, locked ? new Color(0.5f, 0.5f, 0.52f) : GoldText, TextAnchor.UpperLeft, true);
            if (locked)
            {
                string why = specialist ? "Level " + sk.Level + " + specialist job" : "Unlocks at level " + sk.Level;
                Text(new Rect(row.x + 54, row.y + 22, row.width - 62, 18), why, 11, new Color(1f, 0.55f, 0.45f));
                return;
            }
            if (sk.Id == 900)
            {
                Text(new Rect(row.x + 54, row.y + 22, row.width - 62, 18), "Free heal, every job, no rank", 11, Dim);
                Text(new Rect(row.x + 54, row.y + 37, row.width - 62, 16), (sk.CooldownMs / 1000f).ToString("0.#") + " s", 11, Dim, TextAnchor.UpperRight);
                return;
            }
            for (int i = 0; i < 7; i++)
                Fill(new Rect(row.x + 54 + i * 13, row.y + 25, 10, 10), i < sk.Rank ? GoldText : new Color(1f, 1f, 1f, 0.16f));
            Text(new Rect(row.x + 54, row.y + 37, row.width - 62, 16), "Rank " + sk.Rank + (sk.Rank >= 7 ? " (max)" : ""), 10, Color.white, TextAnchor.UpperLeft, true);
            float into = sk.Next == 0 ? 1f : Mathf.Clamp01((float)(sk.Uses - PrevRankUses(sk.Rank)) / Mathf.Max(1, sk.Next - PrevRankUses(sk.Rank)));
            Bar(new Rect(row.x + 116, row.y + 40, 90, 6), into, ChargeCyan);
            Text(new Rect(row.xMax - 138, row.y + 2, 134, 16), (sk.Cost > 0 ? sk.Cost + " FP   " : "") + (sk.CooldownMs / 1000f).ToString("0.#") + " s", 11, Dim, TextAnchor.UpperRight);
            Text(new Rect(row.xMax - 138, row.y + 20, 134, 16), sk.Next == 0 ? sk.Uses + " uses" : sk.Uses + " / " + sk.Next + " uses", 10, Dim, TextAnchor.UpperRight);
        }

        static uint PrevRankUses(int rank)
        {
            uint[] t = { 0, 0, 30, 90, 190, 340, 560, 860 };
            return rank >= 1 && rank < t.Length ? t[rank] : 0;
        }
    }
}
