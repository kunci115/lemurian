using UnityEngine;

namespace Lemurian
{
    /// Level Up Job window: what the job master asks (level and the three trials), your progress as exact numbers, and the button
    /// that appears when everything is done. The server checks every trial again when you press it.
    public static partial class Hud
    {
        static void JobPanel(GameBootstrap g)
        {
            var s = g.S;
            if (!s.JobOpen || s.JobInfo == null) return;
            var j = s.JobInfo;
            var r = new Rect(_w * 0.5f - 230, 120, 460, 380);
            _panels.Add(r);
            Frame(r, Panel, Edge, 2f);
            Text(new Rect(r.x + 16, r.y + 10, 300, 24), "Level Up Job", 18, GoldText, TextAnchor.UpperLeft, true);
            Text(new Rect(r.x + 16, r.y + 42, r.width - 32, 26), j.Title, 22, Color.white, TextAnchor.UpperLeft, true);
            if (j.NextTitle.Length == 0)
            {
                Text(new Rect(r.x + 16, r.y + 84, r.width - 32, 60), "You have reached the highest job there is for now.", 14, Dim, TextAnchor.UpperLeft, false, true);
            }
            else
            {
                Text(new Rect(r.x + 16, r.y + 72, r.width - 32, 20), "Next: " + j.NextTitle, 14, new Color(0.6f, 1f, 0.7f), TextAnchor.UpperLeft, true);
                Text(new Rect(r.x + 16, r.y + 94, r.width - 32, 34), "Your style is the weapon you trained the most. The job locks you to that kind of weapon.", 11, Dim, TextAnchor.UpperLeft, false, true);
                float y = r.y + 138;
                foreach (var row in j.Rows)
                {
                    bool done = row.Have >= row.Need;
                    Text(new Rect(r.x + 16, y, 320, 20), row.Label, 13, done ? new Color(0.6f, 1f, 0.7f) : Color.white, TextAnchor.UpperLeft, true);
                    Text(new Rect(r.xMax - 100, y, 84, 20), row.Have + " / " + row.Need, 13, done ? new Color(0.6f, 1f, 0.7f) : Dim, TextAnchor.UpperRight, true);
                    Bar(new Rect(r.x + 16, y + 22, r.width - 32, 7), row.Need == 0 ? 1f : Mathf.Clamp01((float)row.Have / row.Need), done ? new Color(0.35f, 0.8f, 0.45f) : ChargeCyan);
                    y += 44;
                }
                if (BigButton(new Rect(r.x + 16, r.yMax - 66, r.width - 32, 50), j.CanAdvance ? "LEVEL UP JOB" : "Trials not finished", true, j.CanAdvance)) g.AdvanceJob();
            }
            if (GUI.Button(new Rect(r.xMax - 32, r.y + 6, 24, 24), "x", _btnS ?? GUI.skin.button)) s.JobOpen = false;
        }
    }
}
