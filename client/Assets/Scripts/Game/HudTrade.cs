using Lemurian.Net;
using UnityEngine;

namespace Lemurian
{
    /// Player trading (docs/design/trade.md): the invitation banner and the two-pane window. The exchange itself
    /// is the server's: the client only sends intent (ask, accept, offer, withdraw, kepeng, lock, cancel) and draws
    /// whatever TradeState it last received. Drag a bag entry onto your own pane to offer it; click an offered
    /// entry to take it back.
    public static partial class Hud
    {
        const int TradeCols = 4, TradeRows = 2, TradeCell = 50, TradeGap = 4;
        static GUIStyle _tradeField;
        static bool _tradeUnfocus;
        // Where the own pane was last drawn, so a drag release can land on it before this frame redraws it.
        static Rect _tradeDrop = new Rect(-9999, -9999, 0, 0);

        /// Hand the keyboard back without touching the trade: Esc in the field, or a click elsewhere.
        public static void StopTradeTyping(GameState s) { if (s != null) s.TradeTyping = false; _tradeUnfocus = true; }

        /// True while the trade window shows a pane that accepts drops. Read during drag release, which runs
        /// before this frame's window is drawn, so the rect is the one from the frame before.
        public static bool TradeDropAt(GameState s, Vector2 mouse) { return s != null && s.Trading && _tradeDrop.Contains(mouse); }

        /// The invitation banner: one ask at a time, gone in 20 s or on the first answer.
        static void TradeInvitePanel(GameBootstrap g)
        {
            var s = g.S;
            if (!s.Joined || s.Trading || s.InviteFrom == 0) return;
            if (Time.time - s.InviteT > 20f) { s.InviteFrom = 0; s.InviteName = ""; return; }
            var r = new Rect(_w * 0.5f - 170, 76, 340, 66);
            _panels.Add(r);
            Frame(r, new Color(0.04f, 0.06f, 0.09f, 0.96f), new Color(0.97f, 0.82f, 0.42f, 0.85f), 2f);
            Text(new Rect(r.x + 12, r.y + 6, r.width - 24, 22), s.InviteName + " asks to trade", 16, GoldText, TextAnchor.UpperLeft, true);
            Text(new Rect(r.x + 12, r.y + 26, r.width - 24, 16), "Nothing moves until both sides lock.", 11, Dim);
            if (Button(new Rect(r.x + 12, r.y + 42, 96, 20), "Accept")) g.AcceptTrade();
            if (Button(new Rect(r.x + 116, r.y + 42, 96, 20), "Decline")) g.DeclineTrade();
        }

        /// The window. Two mirrored panes, each a 4x2 grid and a kepeng line; the lock and cancel actions sit below.
        static void TradeWindow(GameBootstrap g)
        {
            var s = g.S;
            if (!s.Trading) { _tradeDrop = new Rect(-9999, -9999, 0, 0); return; }
            var r = new Rect(_w * 0.5f - 300, 150, 600, 302);
            _panels.Add(r);
            Frame(r, Panel, Edge, 2f);
            Text(new Rect(r.x + 14, r.y + 7, 330, 24), "Trade with " + (string.IsNullOrEmpty(s.TradeWithName) ? "another player" : s.TradeWithName), 17, GoldText, TextAnchor.UpperLeft, true);
            if (GUI.Button(new Rect(r.xMax - 32, r.y + 6, 24, 24), "x", _btnS ?? GUI.skin.button)) g.CancelTrade();
            Text(new Rect(r.xMax - 250, r.y + 10, 212, 18), "Esc leaves the table; nothing leaves a bag early.", 11, Dim, TextAnchor.UpperRight);

            float py = r.y + 46, ph = 190;
            var mine = new Rect(r.x + 12, py, 278, ph);
            var theirs = new Rect(r.x + 310, py, 278, ph);
            _tradeDrop = mine;
            TradePane(g, mine, "Your offer", s.TradeMine, s.TradeMineKepeng, s.TradeMineOk, true);
            TradePane(g, theirs, s.TradeWithName + "'s offer", s.TradeTheirs, s.TradeTheirsKepeng, s.TradeTheirsOk, false);

            // ---- the act row
            float ay = r.yMax - 58;
            string state;
            if (s.TradeMineOk && s.TradeTheirsOk) state = "Both hands are on the table...";
            else if (s.TradeMineOk) state = "You are ready; waiting for " + s.TradeWithName + ".";
            else if (s.TradeTheirsOk) state = s.TradeWithName + " is ready. Lock when your side is right.";
            else state = "Any change clears both locks.";
            Text(new Rect(r.x + 14, ay - 4, 360, 18), state, 12, s.TradeMineOk ? new Color(0.6f, 1f, 0.7f) : new Color(0.78f, 0.8f, 0.82f));

            if (Button(new Rect(r.x + 14, ay + 18, 128, 28), s.TradeMineOk ? "Unlock" : "Lock offer")) g.LockTrade(!s.TradeMineOk);
            if (Button(new Rect(r.xMax - 142, ay + 18, 128, 28), "Cancel trade")) g.CancelTrade();

            // A drag held over the own pane glows it as the place to drop.
            if (DragActive(s) && s.DragBag >= 0) Outline(new Rect(mine.x - 2, mine.y - 2, mine.width + 4, mine.height + 4), new Color(1f, 0.86f, 0.45f, 0.8f), 2f);
        }

        /// One side of the table. `editable` is only ever your own side: the server refuses offers from a hand it
        /// did not hear from, so the other pane is display alone.
        static void TradePane(GameBootstrap g, Rect p, string title, System.Collections.Generic.List<TradeLine> lines, ulong kepeng, bool ok, bool editable)
        {
            var s = g.S;
            Frame(p, new Color(0.03f, 0.045f, 0.06f, 0.85f), ok ? new Color(0.45f, 0.9f, 0.6f, 0.9f) : new Color(0.35f, 0.4f, 0.46f, 0.7f));
            Text(new Rect(p.x + 8, p.y + 4, p.width - 88, 18), title, 13, ok ? new Color(0.6f, 1f, 0.7f) : GoldText, TextAnchor.UpperLeft, true);
            Text(new Rect(p.xMax - 84, p.y + 5, 76, 16), ok ? "LOCKED" : "open", 12, ok ? new Color(0.5f, 1f, 0.6f) : Dim, TextAnchor.UpperRight, true);

            float gx = p.x + 8, gy = p.y + 26;
            for (int c = 0; c < TradeCols * TradeRows; c++)
            {
                var cell = new Rect(gx + (c % TradeCols) * (TradeCell + TradeGap), gy + (c / TradeCols) * (TradeCell + TradeGap), TradeCell, TradeCell);
                Fill(cell, new Color(0.02f, 0.03f, 0.04f, 0.9f));
                Fill(new Rect(cell.x, cell.y, cell.width, 1f), new Color(1f, 1f, 1f, 0.1f));
                if (c >= lines.Count) continue;
                var line = lines[c];
                bool have; var it = s.ByUid(line.Uid, out have);
                var col = have ? ItemColor(it) : new Color(0.55f, 0.57f, 0.6f);
                Fill(new Rect(cell.x + 2, cell.y + 2, cell.width - 4, cell.height - 4), new Color(col.r * 0.25f, col.g * 0.25f, col.b * 0.25f, 0.9f));
                Fill(new Rect(cell.x + 2, cell.y + 2, cell.width - 4, 2f), new Color(col.r, col.g, col.b, 0.8f));
                if (have) GUI.DrawTexture(new Rect(cell.x + 4, cell.y + 4, cell.width - 8, cell.height - 8), ItemIcons.For(it));
                else Text(cell, "?", 20, Dim, TextAnchor.MiddleCenter, true);
                if (line.Count > 1) Text(new Rect(cell.x, cell.yMax - 17, cell.width - 4, 15), line.Count.ToString(), 12, Color.white, TextAnchor.LowerRight, true);
                if (line.Grade > 0) Text(new Rect(cell.x, cell.y + 3, cell.width - 4, 12), "+" + line.Grade, 11, GradeGold(line.Grade), TextAnchor.UpperRight, true);
                if (!editable) continue;
                if (cell.Contains(Mouse()))
                {
                    Fill(cell, new Color(1f, 1f, 1f, 0.12f));
                    if (have) Text(new Rect(p.x + 8, p.yMax - 18, p.width - 16, 16), it.Name + "   click to take back", 11, new Color(1f, 0.86f, 0.6f));
                    if (GUI.Button(cell, GUIContent.none, GUIStyle.none)) g.WithdrawItem(line.Uid);
                }
            }
            // ---- kepeng line
            float ky = gy + TradeRows * (TradeCell + TradeGap) + 4;
            Text(new Rect(p.x + 8, ky + 2, 52, 20), "Kepeng", 12, new Color(1f, 0.92f, 0.5f), TextAnchor.UpperLeft, true);
            if (!editable)
            {
                Text(new Rect(p.x + 62, ky + 2, p.width - 70, 20), kepeng + " kepeng", 12, new Color(0.85f, 0.88f, 0.9f), TextAnchor.UpperLeft, true);
                return;
            }
            if (_tradeField == null) _tradeField = new GUIStyle(GUI.skin.textField) { fontSize = 13, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(6, 6, 2, 2) };
            GUI.SetNextControlName("lemurian-tradefield");
            string txt = GUI.TextField(new Rect(p.x + 62, ky, p.width - 128, 22), s.TradeKepengText ?? "", 18, _tradeField);
            txt = Digits(txt);
            bool wasTyping = s.TradeTyping;
            s.TradeTyping = GUI.GetNameOfFocusedControl() == "lemurian-tradefield";
            if (_tradeUnfocus) { GUI.FocusControl(""); _tradeUnfocus = false; s.TradeTyping = false; }
            if (txt != s.TradeKepengText) s.TradeKepengText = txt;
            // Enter commits the number and hands the keyboard back; the field never holds a trade hostage.
            if (s.TradeTyping && Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter))
            {
                CommitKepeng(g);
                GUI.FocusControl("");
                s.TradeTyping = false;
                Event.current.Use();
            }
            // Leaving the field settles whatever was typed, so walking away does not strand an uncommitted number.
            else if (wasTyping && !s.TradeTyping) CommitKepeng(g);
            Text(new Rect(p.x + p.width - 62, ky + 2, 56, 20), "of " + s.Kepeng, 11, Dim, TextAnchor.UpperRight);
        }

        static void CommitKepeng(GameBootstrap g)
        {
            var s = g.S;
            if (!s.Trading) return;
            ulong v = 0;
            ulong.TryParse(s.TradeKepengText ?? "", out v);
            if (v > s.Kepeng) v = s.Kepeng;            // the server clamps too, but the field should not promise more
            s.TradeKepengText = v == 0 ? "" : v.ToString();
            if (v != s.TradeMineKepeng) g.SetTradeKepeng(v);
        }

        static string Digits(string t)
        {
            if (string.IsNullOrEmpty(t)) return "";
            var sb = new System.Text.StringBuilder(t.Length);
            foreach (char ch in t) if (ch >= '0' && ch <= '9' && sb.Length < 18) sb.Append(ch);
            return sb.ToString();
        }
    }
}
