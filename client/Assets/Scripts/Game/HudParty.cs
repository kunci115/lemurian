using System.Collections.Generic;
using Lemurian.Net;
using UnityEngine;

namespace Lemurian
{
    /// The party roster and its invitation (docs/design/party.md). The server owns every rule — who may invite,
    /// how far credit carries, when a party disbands — and sends the roster on change and once a second for HP.
    /// This file only draws what it last received.
    public static partial class Hud
    {
        static readonly Color PartyGreen = new Color(0.35f, 0.8f, 0.55f);

        /// The roster, under the player frame: one row each with name, level and an HP bar. The leader is marked
        /// and only the leader sees the invite hint; anyone sees the way out.
        static void PartyPanel(GameBootstrap g)
        {
            var s = g.S;
            if (!s.InParty) return;
            int rows = Mathf.Min(s.Party.Count, 4);
            // Right column, under the minimap: the left column belongs to the player frame and the quest tracker.
            var r = new Rect(_w - 314, 194, 300, 30 + rows * 30);
            _panels.Add(r);
            Frame(r, Panel, Edge);
            Text(new Rect(r.x + 10, r.y + 4, 180, 20), "Party", 15, GoldText, TextAnchor.UpperLeft, true);
            Text(new Rect(r.xMax - 84, r.y + 6, 48, 16), s.Party.Count + " / 4", 11, Dim, TextAnchor.UpperRight);
            if (GUI.Button(new Rect(r.xMax - 34, r.y + 4, 24, 20), "x", _btnS ?? GUI.skin.button)) g.LeaveParty();

            for (int i = 0; i < rows; i++)
            {
                var m = s.Party[i];
                float y = r.y + 28 + i * 30;
                bool me = m.Id == s.MyId;
                bool leader = m.Id == s.PartyLeader;
                var name = m.Hp == 0 ? new Color(0.75f, 0.45f, 0.42f) : me ? new Color(0.8f, 0.92f, 1f) : new Color(0.82f, 0.85f, 0.88f);
                Text(new Rect(r.x + 10, y, 190, 17), (leader ? "◆ " : "") + m.Name + (me ? "  (you)" : ""), 13, name, TextAnchor.UpperLeft, true);
                Text(new Rect(r.xMax - 58, y, 46, 16), "Lv " + m.Level, 11, Dim, TextAnchor.UpperRight);
                var hp = new Rect(r.x + 10, y + 17, r.width - 20, 9);
                Bar(hp, m.MaxHp == 0 ? 0f : (float)m.Hp / m.MaxHp, m.Hp == 0 ? new Color(0.4f, 0.4f, 0.42f) : PartyGreen);
                Text(new Rect(r.x + 10, y + 16, r.width - 20, 12), m.Hp + " / " + m.MaxHp, 9, Color.white, TextAnchor.MiddleCenter);
            }
        }

        /// The invitation banner: one ask at a time, gone in 20 s or on the first answer. It sits below the trade
        /// invitation so the two never cover each other.
        static void PartyInvitePanel(GameBootstrap g)
        {
            var s = g.S;
            if (!s.Joined || s.PartyInviteFrom == 0) return;
            if (Time.time - s.PartyInviteT > 20f) { s.PartyInviteFrom = 0; s.PartyInviteName = ""; return; }
            float y = s.InviteFrom != 0 ? 148 : 76;
            var r = new Rect(_w * 0.5f - 170, y, 340, 66);
            _panels.Add(r);
            Frame(r, new Color(0.04f, 0.06f, 0.09f, 0.96f), new Color(0.55f, 0.85f, 0.6f, 0.9f), 2f);
            Text(new Rect(r.x + 12, r.y + 6, r.width - 24, 22), s.PartyInviteName + " invites you to a party", 16, GoldText, TextAnchor.UpperLeft, true);
            Text(new Rect(r.x + 12, r.y + 26, r.width - 24, 16), "Up to four share kills and quest credit nearby.", 11, Dim);
            if (Button(new Rect(r.x + 12, r.y + 42, 96, 20), "Accept")) g.AcceptParty();
            if (Button(new Rect(r.x + 116, r.y + 42, 96, 20), "Decline")) g.DeclineParty();
        }
    }
}
