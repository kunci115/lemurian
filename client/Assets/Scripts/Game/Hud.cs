using System.Collections.Generic;
using System.Text;
using Lemurian.Net;
using UnityEngine;

namespace Lemurian
{
    /// Immediate-mode HUD (OnGUI): no packages or prefabs needed. Virtual canvas is 720 units tall.
    public static partial class Hud
    {
        static readonly Color Panel = new Color(0.05f, 0.07f, 0.09f, 0.82f);
        static readonly Color Edge = new Color(0.69f, 0.48f, 0.23f, 1f);
        static readonly Color GoldText = new Color(0.97f, 0.82f, 0.42f);
        static readonly Color Dim = new Color(0.72f, 0.76f, 0.78f);
        static readonly Color HpRed = new Color(0.78f, 0.16f, 0.16f);
        static readonly Color ChargeCyan = new Color(0.20f, 0.80f, 0.85f);
        static readonly Color XpGold = new Color(0.88f, 0.70f, 0.20f);

        static Texture2D _white;
        static readonly Dictionary<int, GUIStyle> Styles = new Dictionary<int, GUIStyle>();
        static GUIStyle _btn;
        static float _scale = 1f;
        static float _w = 1280f;

        static Texture2D White
        {
            get
            {
                if (_white == null) { _white = new Texture2D(1, 1); _white.SetPixel(0, 0, Color.white); _white.Apply(); }
                return _white;
            }
        }

        static void Fill(Rect r, Color c) { var o = GUI.color; GUI.color = c; GUI.DrawTexture(r, White); GUI.color = o; }

        static GUIStyle _frameStyle;

        static void Frame(Rect r, Color fill, Color border, float b = 1.5f)
        {
            Fill(r, fill);
            if (r.width >= 30f && r.height >= 30f)
            {
                if (_frameStyle == null)
                {
                    _frameStyle = new GUIStyle { border = new RectOffset(14, 14, 14, 14) };
                    _frameStyle.normal.background = Icons.Frame();
                }
                var o = GUI.color;
                GUI.color = Color.white;
                _frameStyle.Draw(r, GUIContent.none, false, false, false, false);
                GUI.color = o;
                return;
            }
            Fill(new Rect(r.x, r.y, r.width, b), border);
            Fill(new Rect(r.x, r.yMax - b, r.width, b), border);
            Fill(new Rect(r.x, r.y, b, r.height), border);
            Fill(new Rect(r.xMax - b, r.y, b, r.height), border);
        }

        static bool _skinDone;

        /// Buttons: dark lacquer with a bronze edge; lighter on hover, darker and pushed when pressed.
        static void InitSkin()
        {
            if (_skinDone) return;
            _skinDone = true;
            var b = GUI.skin.button;
            b.normal.background = ButtonTex(new Color(0.07f, 0.09f, 0.11f), new Color(0.55f, 0.4f, 0.2f));
            b.hover.background = ButtonTex(new Color(0.16f, 0.15f, 0.12f), new Color(0.95f, 0.78f, 0.38f));
            b.active.background = ButtonTex(new Color(0.03f, 0.04f, 0.05f), new Color(0.75f, 0.55f, 0.25f));
            b.onNormal.background = b.normal.background; b.onHover.background = b.hover.background; b.onActive.background = b.active.background;
            b.border = new RectOffset(5, 5, 5, 5);
            b.normal.textColor = GoldText; b.hover.textColor = Color.white; b.active.textColor = new Color(0.8f, 0.8f, 0.8f);
        }

        static Texture2D ButtonTex(Color fill, Color edge)
        {
            const int n = 16;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int d = Mathf.Min(Mathf.Min(x, n - 1 - x), Mathf.Min(y, n - 1 - y));
                    Color c = d == 0 ? edge : d == 1 ? Color.Lerp(edge, fill, 0.6f) : fill * (1f + 0.12f * (y / (float)n));
                    if ((x == 0 || x == n - 1) && (y == 0 || y == n - 1)) c = Color.clear;
                    c.a = c.a == 0f ? 0f : 1f;
                    px[y * n + x] = c;
                }
            t.SetPixels(px); t.Apply();
            return t;
        }

        static Font _title, _body, _bodyBold;
        static void LoadFonts()
        {
            if (_title != null) return;
            _title = Resources.Load<Font>("Fonts/Marcellus-Regular");
            _body = Resources.Load<Font>("Fonts/Lato-Regular");
            _bodyBold = Resources.Load<Font>("Fonts/Lato-Bold");
        }

        /// Headings (bold text of 15 units or more) use the display face Marcellus, everything else Lato (bold = Lato Bold).
        /// The faces carry their own weight, so no synthetic bold is applied.
        static GUIStyle Style(int size, bool bold, TextAnchor a, bool wrap, bool italic)
        {
            LoadFonts();
            int key = size * 1000 + (bold ? 500 : 0) + (wrap ? 100 : 0) + (italic ? 50 : 0) + (int)a;
            if (Styles.TryGetValue(key, out var s)) return s;
            s = new GUIStyle(GUI.skin.label) { fontSize = size, alignment = a, wordWrap = wrap, richText = false };
            bool heading = bold && size >= 15;
            Font f = heading ? _title : bold ? _bodyBold : _body;
            if (f != null) { s.font = f; s.fontStyle = italic && !heading ? FontStyle.Italic : FontStyle.Normal; }
            else s.fontStyle = bold && italic ? FontStyle.BoldAndItalic : bold ? FontStyle.Bold : italic ? FontStyle.Italic : FontStyle.Normal;
            s.clipping = TextClipping.Overflow;
            Styles[key] = s;
            return s;
        }

        static void Text(Rect r, string t, int size, Color c, TextAnchor a = TextAnchor.UpperLeft, bool bold = false, bool wrap = false, bool italic = false)
        {
            var st = Style(size, bold, a, wrap, italic);
            var o = GUI.contentColor;
            GUI.contentColor = new Color(0, 0, 0, 0.85f * c.a);
            GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), t, st);
            GUI.contentColor = c;
            GUI.Label(r, t, st);
            GUI.contentColor = o;
        }

        /// Text with a one-pixel outline all round, for writing that floats over the world (names, hints): the
        /// single drop shadow disappears against bright sky and busy stone alike.
        static void TextOutlined(Rect r, string t, int size, Color c, TextAnchor a = TextAnchor.UpperLeft, bool bold = false, bool wrap = false, bool italic = false)
        {
            var st = Style(size, bold, a, wrap, italic);
            var o = GUI.contentColor;
            GUI.contentColor = new Color(0, 0, 0, 0.92f * c.a);
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    if (dx != 0 || dy != 0) GUI.Label(new Rect(r.x + dx, r.y + dy, r.width, r.height), t, st);
            GUI.contentColor = c;
            GUI.Label(r, t, st);
            GUI.contentColor = o;
        }

        static void Bar(Rect r, float frac, Color fill)
        {
            Fill(r, new Color(0, 0, 0, 0.6f));
            Fill(new Rect(r.x + 1, r.y + 1, (r.width - 2) * Mathf.Clamp01(frac), r.height - 2), fill);
        }

        static bool Button(Rect r, string label)
        {
            if (_btn == null)
            {
                LoadFonts();
                _btn = new GUIStyle(GUI.skin.button) { fontSize = 16, fontStyle = _bodyBold != null ? FontStyle.Normal : FontStyle.Bold, font = _bodyBold };
                _btn.normal.textColor = GoldText; _btn.hover.textColor = Color.white; _btn.active.textColor = Color.white;
            }
            return GUI.Button(r, label, _btn);
        }

        static bool ToGui(Camera cam, Vector3 world, out Vector2 p)
        {
            var sp = cam.WorldToScreenPoint(world);
            p = new Vector2(sp.x / _scale, (Screen.height - sp.y) / _scale);
            return sp.z > 0.1f;
        }

        public static void Draw(GameBootstrap g)
        {
            var s = g.S;
            InitSkin();
            var evType = Event.current.type; bool wasClick = false;
            GUI.changed = false;
            _scale = Mathf.Min(Screen.height / 720f, Screen.width / 1280f);
            _w = Screen.width / _scale;
            var prev = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(_scale, _scale, 1f));
            if (!s.Joined) { Screens(g); if (evType == EventType.MouseUp && GUI.changed) g.UiClick(); GUI.matrix = prev; return; }

            BeginPanels();
            ResolveDrag(g);
            DevDrag(s);
            WorldLabels(g);
            HurtVignette(s);
            PlayerFrame(g);
            PartyPanel(g);
            TargetFrame(g);
            BossBar(g);
            if (!s.ShowEquipment) QuestTracker(g); // the equipment sheet sits over the tracker's corner
            Minimap(g);
            Hotbar(g);
            MessageLog(s);
            ChatBox(s);
            ChannelBar(s);
            if (!string.IsNullOrEmpty(s.Prompt) && s.Dialogue == null && !s.Dead)
                Text(new Rect(0, 720 - 150, _w, 26), s.Prompt, 19, new Color(1f, 0.95f, 0.6f), TextAnchor.UpperCenter, true);
            Banners(s);
            TradeInvitePanel(g);
            PartyInvitePanel(g);
            if (s.Dialogue != null) DialoguePanel(g);
            ShopPanel(g);
            AutoPanel(g);
            SkillsPanel(g);
            JobPanel(g);
            BagWindows(g);
            TradeWindow(g);
            BagBar(g);
            BagTooltip(g);
            if (s.ShowEquipment) EquipmentPanel(g);
            if (s.ShowQuests) QuestPanel(g);
            if (s.ShowOptions) OptionsPanel(g);
            if (s.ShowHelp) HelpPanel(g);
            if (s.ShowMap) WorldMap(g);
            if (s.Dead) DeathOverlay(s);
            wasClick = evType == EventType.MouseUp && GUI.changed;
            if (wasClick) g.UiClick();
            if (Time.time - s.LastPacket > 3f) Text(new Rect(0, 90, _w, 30), "Connection lost. Is the server running?", 20, new Color(1f, 0.45f, 0.35f), TextAnchor.UpperCenter, true);
            ResolveBarDrag(g);
            DragGhost(g);
            GUI.matrix = prev;
        }

        // ------------------------------------------------------------ title

        // Base jobs are the same for every people; the six cards differ only in the specialist
        // path a character grows into at level 30, which the people's story shapes.
        static readonly string[][] ClassCards =
        {
            new[] { "Bolt", "Base job: Piercing Shot. Atlantean specialist: Lattice Gunner.", "Piercing Shot", "Raking Line", "Scatter Volley" },
            new[] { "Weave", "Base job: Spark Dart. Atlantean specialist: Forgewright.", "Spark Dart", "Ember Bloom", "Arc Surge" },
            new[] { "Blade", "Base job: Rising Cut. Atlantean specialist: Aegis Warden.", "Rising Cut", "Breaker's Arc", "Closing Step" },
            new[] { "Blade", "Base job: Rising Cut. Garudhar specialist: Emberblade.", "Rising Cut", "Breaker's Arc", "Closing Step" },
            new[] { "Bolt", "Base job: Piercing Shot. Garudhar specialist: Windrider.", "Piercing Shot", "Raking Line", "Scatter Volley" },
            new[] { "Weave", "Base job: Spark Dart. Garudhar specialist: Pyre-caller.", "Spark Dart", "Ember Bloom", "Arc Surge" },
        };

        static string _email = "", _pw = "";
        static GUIStyle _field;

        static int _authMode;   // 0 closed, 1 sign in, 2 create account

        /// Signed-in chip, top right of the title screen.
        static void AccountChip(GameBootstrap g)
        {
            var s = g.S; if (s.AccountEmail.Length == 0) return;
            var r = new Rect(_w - 340, 16, 324, 40);
            Frame(r, new Color(0.04f, 0.08f, 0.1f, 0.85f), Edge);
            Text(new Rect(r.x + 12, r.y + 4, r.width - 110, 32), s.AccountEmail, 13, new Color(0.6f, 1f, 0.7f), TextAnchor.MiddleLeft, true);
            if (Button(new Rect(r.xMax - 94, r.y + 6, 84, 28), "Sign out")) g.SignOut();
        }

        /// Centered sign-in / create-account dialog. Closes itself when the server accepts.
        static void AuthDialog(GameBootstrap g)
        {
            var s = g.S;
            if (s.AccountEmail.Length > 0) { _authMode = 0; return; }
            if (_field == null) { _field = new GUIStyle(GUI.skin.textField) { fontSize = 16 }; }
            Fill(new Rect(0, 0, _w, 720), new Color(0, 0, 0, 0.6f));
            var r = new Rect(_w * 0.5f - 210, 190, 420, 330);
            Frame(r, new Color(0.04f, 0.07f, 0.09f, 0.97f), Edge, 2f);
            bool reg = _authMode == 2;
            Text(new Rect(r.x + 24, r.y + 18, r.width - 48, 34), reg ? "Create account" : "Sign in", 26, GoldText, TextAnchor.UpperLeft, true);
            Text(new Rect(r.x + 24, r.y + 54, r.width - 48, 36), reg ? "Keep your character on any device. 8 characters or more for the password." : "Welcome back. Your characters are waiting.", 13, Dim, TextAnchor.UpperLeft, false, true);
            Text(new Rect(r.x + 24, r.y + 96, 200, 18), "Email", 12, Dim);
            _email = GUI.TextField(new Rect(r.x + 24, r.y + 114, r.width - 48, 32), _email, 254, _field);
            Text(new Rect(r.x + 24, r.y + 154, 200, 18), "Password", 12, Dim);
            _pw = GUI.PasswordField(new Rect(r.x + 24, r.y + 172, r.width - 48, 32), _pw, '*', 128, _field);
            if (BigButton(new Rect(r.x + 24, r.y + 218, r.width - 48, 46), s.AuthBusy ? "..." : (reg ? "CREATE ACCOUNT" : "SIGN IN"), true, !s.AuthBusy)) g.Auth(reg, _email, _pw);
            Text(new Rect(r.x + 24, r.y + 270, r.width - 48, 20), s.AuthMsg, 12, new Color(1f, 0.85f, 0.5f), TextAnchor.UpperLeft, false, true);
            if (Button(new Rect(r.x + 24, r.yMax - 38, 190, 26), reg ? "I have an account" : "New here? Create account")) { _authMode = reg ? 1 : 2; s.AuthMsg = ""; }
            if (Button(new Rect(r.xMax - 114, r.yMax - 38, 90, 26), "Close")) { _authMode = 0; s.AuthMsg = ""; }
        }

        static void Title(GameBootstrap g)
        {
            Fill(new Rect(0, 0, _w, 720), new Color(0.03f, 0.05f, 0.07f, 1f));
            Text(new Rect(0, 40, _w, 80), "LEMURIAN", 64, GoldText, TextAnchor.UpperCenter, true);
            Text(new Rect(0, 112, _w, 30), "The Drowning of Sundara", 22, Dim, TextAnchor.UpperCenter, false, false, true);
            if (g.S.ChosenClass == 0) AccountChip(g);
            if (g.S.ChosenClass != 0)
            {
                Text(new Rect(0, 340, _w, 30), g.S.Status, 20, Color.white, TextAnchor.UpperCenter);
                Text(new Rect(0, 380, _w, 30), GameBootstrap.BaseJobName(g.S.ChosenClass) + "  -  " + (g.S.ChosenClass >= 4 ? "Ash Peak Reach" : "Kemuning Reach"), 16, new Color(0.5f, 0.6f, 0.62f), TextAnchor.UpperCenter);
                return;
            }
            Text(new Rect(0, 165, _w, 30), "Choose your path", 24, Color.white, TextAnchor.UpperCenter, true);
            string[] race = { "ATLANTEANS  -  the Forged", "GARUDHAR  -  the Highborn" };
            string[] blurb = { "Tech-leaning. Crystal engines, spirit-bound machines. Begin at Kemuning Reach.", "Nature-leaning. Fire, wind and sworn oaths. Begin at Ash Peak Reach." };
            for (int rc = 0; rc < 2; rc++)
            {
                float x0 = rc == 0 ? 96f : 706f;
                Text(new Rect(x0, 215, 480, 26), race[rc], 20, rc == 0 ? new Color(0.45f, 0.9f, 0.95f) : new Color(1f, 0.6f, 0.3f), TextAnchor.UpperLeft, true);
                Text(new Rect(x0, 240, 480, 40), blurb[rc], 13, Dim, TextAnchor.UpperLeft, false, true);
                for (int i = 0; i < 3; i++)
                {
                    int cls = rc * 3 + i + 1;
                    var card = new Rect(x0 + i * 162, 292, 150, 270);
                    bool hover = card.Contains(Event.current.mousePosition);
                    Frame(card, hover ? new Color(0.14f, 0.16f, 0.20f, 0.98f) : Panel, hover ? GoldText : Edge, hover ? 2.5f : 1.5f);
                    var c = ClassCards[cls - 1];
                    Text(new Rect(card.x + 8, card.y + 10, card.width - 16, 44), c[0], 18, GoldText, TextAnchor.UpperLeft, true, true);
                    Text(new Rect(card.x + 8, card.y + 58, card.width - 16, 50), c[1], 13, Color.white, TextAnchor.UpperLeft, false, true);
                    for (int k = 0; k < 3; k++)
                        Text(new Rect(card.x + 8, card.y + 124 + k * 26, card.width - 16, 22), "Lv1  " + c[2 + k], 12, rc == 0 ? new Color(0.6f, 0.9f, 0.95f) : new Color(1f, 0.75f, 0.5f));
                    if (GUI.Button(card, GUIContent.none, GUIStyle.none)) g.ChooseClass((ushort)cls);
                }
            }
            Text(new Rect(0, 640, _w, 24), "Click a class to begin. The game starts its own local server.", 14, new Color(0.5f, 0.6f, 0.62f), TextAnchor.UpperCenter);
        }

        // ------------------------------------------------------------ frames

        static readonly Color EnergyGreen = new Color(0.62f, 0.85f, 0.25f);

        /// Top-left status block: job, level, HP, FP, Energy and a thin XP bar. (Only HP is shown for anyone else.)
        static void PlayerFrame(GameBootstrap g)
        {
            var s = g.S;
            var r = new Rect(10, 10, 300, 108);
            _panels.Add(r);
            Frame(r, Panel, Edge);
            Text(new Rect(r.x + 10, r.y + 4, 200, 22), s.Me.JobTier >= 2 ? GameBootstrap.ClassName(s.ChosenClass) : GameBootstrap.BaseJobName(s.ChosenClass), 17, GoldText, TextAnchor.UpperLeft, true);
            Text(new Rect(r.xMax - 70, r.y + 4, 60, 22), "Lv " + s.Me.Level, 17, Color.white, TextAnchor.UpperRight, true);
            var hp = new Rect(r.x + 10, r.y + 28, r.width - 20, 18);
            Bar(hp, s.Me.MaxHp == 0 ? 0 : (float)s.Me.Hp / s.Me.MaxHp, HpRed);
            Text(hp, "HP  " + s.Me.Hp + " / " + s.Me.MaxHp, 13, Color.white, TextAnchor.MiddleCenter, true);
            var fp = new Rect(r.x + 10, r.y + 50, r.width - 20, 15);
            Bar(fp, s.Me.MaxFp == 0 ? 0 : (float)s.Me.Resource / s.Me.MaxFp, new Color(0.25f, 0.5f, 0.95f));
            Text(fp, "FP  " + s.Me.Resource + " / " + s.Me.MaxFp, 12, Color.white, TextAnchor.MiddleCenter, true);
            var en = new Rect(r.x + 10, r.y + 69, r.width - 20, 13);
            Bar(en, s.Me.Energy / 100f, s.Me.Energy < 25 ? new Color(0.9f, 0.45f, 0.2f) : EnergyGreen);
            Text(en, "Energy  " + s.Me.Energy, 11, Color.white, TextAnchor.MiddleCenter);
            var xp = new Rect(r.x + 10, r.y + 90, r.width - 20, 6);
            Bar(xp, s.Me.XpNext == 0 ? 0 : (float)s.Me.Xp / s.Me.XpNext, XpGold);
        }

        static void TargetFrame(GameBootstrap g)
        {
            var s = g.S;
            if (s.Target == 0 || !g.Ents.TryGetValue(s.Target, out var e) || e.T == null) return;
            // Another player: name, vitals and the way into a trade. Mobs keep the frame below; NPCs and effects
            // never take the ring.
            if (!e.IsMob)
            {
                if (e.IsNpc || e.IsFx || e.Id == s.MyId) return;
                var pr = new Rect(_w * 0.5f - 180, 12, 360, 52);
                Frame(pr, Panel, Edge);
                Text(new Rect(pr.x + 10, pr.y + 4, 150, 22), string.IsNullOrEmpty(e.Name) ? "Adventurer" : e.Name, 16, new Color(0.75f, 0.9f, 1f), TextAnchor.UpperLeft, true);
                if (e.Level > 0) Text(new Rect(pr.x + 164, pr.y + 6, 44, 18), "Lv " + e.Level, 13, Color.white, TextAnchor.UpperLeft);
                if (Button(new Rect(pr.xMax - 76, pr.y + 5, 66, 20), "Trade")) g.RequestTrade();
                if (Button(new Rect(pr.xMax - 146, pr.y + 5, 66, 20), "Party")) g.RequestPartyInvite();
                var php = new Rect(pr.x + 10, pr.y + 28, pr.width - 20, 16);
                Bar(php, e.MaxHp == 0 ? 0f : (float)e.Hp / e.MaxHp, new Color(0.35f, 0.8f, 0.55f));
                Text(php, e.Hp + " / " + e.MaxHp, 12, Color.white, TextAnchor.MiddleCenter, true);
                return;
            }
            var r = new Rect(_w * 0.5f - 160, 12, 320, 52);
            Frame(r, Panel, Edge);
            string name = g.MobName(e.Kind);
            bool boss = g.MobIsBoss(e.Kind);
            Text(new Rect(r.x + 10, r.y + 4, 240, 22), name, boss ? 18 : 16, boss ? new Color(1f, 0.45f, 0.6f) : LevelColor(s.Me.Level, e.Level), TextAnchor.UpperLeft, true);
            Text(new Rect(r.xMax - 70, r.y + 4, 60, 22), "Lv " + e.Level, 15, Color.white, TextAnchor.UpperRight, true);
            var hp = new Rect(r.x + 10, r.y + 28, r.width - 20, 16);
            Bar(hp, e.MaxHp == 0 ? 0 : (float)e.Hp / e.MaxHp, boss ? new Color(0.85f, 0.2f, 0.55f) : HpRed);
            Text(hp, e.Hp + " / " + e.MaxHp, 12, Color.white, TextAnchor.MiddleCenter, true);
        }

        /// Open-world pit boss: the target if it is one, otherwise the nearest boss in reach. Name, big bar, phase
        /// pips, the enraged state, adds, and the telegraphed cast's own bar underneath.
        static void BossBar(GameBootstrap g)
        {
            var s = g.S;
            Entity boss = null;
            if (s.Target != 0 && g.Ents.TryGetValue(s.Target, out var t) && t.IsMob && t.Hp > 0 && g.MobIsBoss(t.Kind)) boss = t;
            if (boss == null && g.MeEnt != null && g.MeEnt.T != null)
            {
                float best = 70f * 70f;
                foreach (var kv in g.Ents)
                {
                    var e = kv.Value;
                    if (!e.IsMob || e.Hp == 0 || e.T == null || !g.MobIsBoss(e.Kind)) continue;
                    float d = (e.T.position - g.MeEnt.T.position).sqrMagnitude;
                    if (d < best) { best = d; boss = e; }
                }
            }
            if (boss == null) return;
            var r = new Rect(_w * 0.5f - 260, 70, 520, 66);
            Frame(r, Panel, Edge);
            Text(new Rect(r.x + 12, r.y + 2, 380, 22), g.MobName(boss.Kind), 18, new Color(1f, 0.5f, 0.65f), TextAnchor.UpperLeft, true);
            Text(new Rect(r.xMax - 110, r.y + 3, 100, 20), boss.Enraged ? "ENRAGED" : "Lv " + boss.Level, 14,
                boss.Enraged ? new Color(1f, 0.3f, 0.3f) : Color.white, TextAnchor.UpperRight, true);
            var hp = new Rect(r.x + 12, r.y + 25, r.width - 24, 18);
            Bar(hp, boss.MaxHp == 0 ? 0f : (float)boss.Hp / boss.MaxHp,
                boss.Enraged ? new Color(0.95f, 0.2f, 0.25f) : new Color(0.75f, 0.18f, 0.5f));
            Text(hp, boss.Hp + " / " + boss.MaxHp, 12, Color.white, TextAnchor.MiddleCenter, true);
            for (int i = 0; i < 3; i++)
                Fill(new Rect(r.x + 12 + i * 14, r.y + 47, 10, 7),
                    i < boss.Phase ? new Color(1f, 0.55f, 0.2f) : new Color(0.32f, 0.28f, 0.30f));
            int adds = 0;
            if (boss.T != null)
                foreach (var kv in g.Ents)
                {
                    var a = kv.Value;
                    if (a == boss || !a.IsMob || a.Hp == 0 || a.T == null || g.MobIsBoss(a.Kind)) continue;
                    if ((a.T.position - boss.T.position).sqrMagnitude < 30f * 30f) adds++;
                }
            if (adds > 0) Text(new Rect(r.x + 60, r.y + 43, 120, 16), "Adds " + adds, 11, new Color(1f, 0.8f, 0.5f), TextAnchor.UpperLeft);
            if (s.Cast != null && s.Cast.Mob == boss.Id && s.CastEnd > Time.time)
            {
                float f = Mathf.Clamp01((Time.time - s.CastStart) / Mathf.Max(0.01f, s.CastEnd - s.CastStart));
                Bar(new Rect(r.x + 12, r.y + 56, r.width - 24, 7), f, new Color(1f, 0.72f, 0.2f));
                Text(new Rect(r.x + 200, r.y + 44, r.width - 400, 16), "Burning ring — stone shelters", 11,
                    new Color(1f, 0.9f, 0.7f), TextAnchor.UpperCenter);
            }
        }

        static Color LevelColor(uint mine, int theirs)
        {
            int d = theirs - (int)mine;
            if (d >= 4) return new Color(1f, 0.3f, 0.25f);
            if (d >= 2) return new Color(1f, 0.7f, 0.25f);
            if (d <= -4) return new Color(0.6f, 0.65f, 0.65f);
            if (d <= -2) return new Color(0.5f, 0.9f, 0.5f);
            return Color.white;
        }

        // ------------------------------------------------------------ quests

        static void QuestTracker(GameBootstrap g)
        {
            var s = g.S;
            // A soft plate keeps the tracker readable when a world label (an NPC name, a mob's) falls behind it; world
            // labels are drawn first, so this covers them instead of the two writings tangling.
            var plate = new Color(0.02f, 0.035f, 0.045f, 0.62f);
            if (s.Quests.Count == 0)
            {
                Fill(new Rect(6, 123, 306, 49), plate);
                Fill(new Rect(6, 123, 2, 49), new Color(0.84f, 0.66f, 0.3f, 0.5f));
                TextOutlined(new Rect(12, 126, 290, 40), s.Hint, 14, new Color(0.84f, 0.86f, 0.84f), TextAnchor.UpperLeft, false, true, true);
                return;
            }
            float y = 126;
            float h = 3 + 18; // plate edge to QUESTS line
            foreach (var q in s.Quests)
            {
                string line = QuestLine(g, q);
                h += 20 + 20 + (line.Length > 38 ? 16 : 0) + 6;
            }
            h += 6;
            Fill(new Rect(6, 123, 306, h), plate);
            Fill(new Rect(6, 123, 2, h), new Color(0.84f, 0.66f, 0.3f, 0.5f));
            TextOutlined(new Rect(12, y, 280, 20), "QUESTS", 12, new Color(0.62f, 0.74f, 0.76f), TextAnchor.UpperLeft, true);
            y += 18;
            foreach (var q in s.Quests)
            {
                bool ready = q.Status == 1;
                TextOutlined(new Rect(12, y, 290, 20), q.Title, 16, ready ? new Color(0.5f, 1f, 0.6f) : GoldText, TextAnchor.UpperLeft, true);
                y += 20;
                string line = QuestLine(g, q);
                TextOutlined(new Rect(18, y, 280, 40), line, 13, ready ? new Color(0.6f, 1f, 0.7f) : Color.white, TextAnchor.UpperLeft, false, true);
                y += 20 + (line.Length > 38 ? 16 : 0) + 6;
            }
        }

        /// The tracker line: step text, count when there is one, and how far the server-placed target is.
        static string QuestLine(GameBootstrap g, QuestLog q)
        {
            string line = q.Status == 1 ? q.Text : q.Text + (q.Goal > 1 ? "  (" + q.Progress + "/" + q.Goal + ")" : "");
            var me = g.MeEnt;
            if (me != null && me.T != null && q.Radius > 0f)
                line += "  \u00b7  " + Mathf.RoundToInt(Vector2.Distance(new Vector2(me.T.position.x, me.T.position.z), new Vector2(q.X, q.Y))) + " m";
            return line;
        }

        // ------------------------------------------------------------ minimap

        static void Minimap(GameBootstrap g)
        {
            var s = g.S;
            float size = 150f;
            var r = new Rect(_w - size - 14, 36, size, size);
            Text(new Rect(r.x - 40, 10, size + 40, 22), s.ZoneName, 17, GoldText, TextAnchor.UpperRight, true);
            Frame(r, new Color(0.04f, 0.18f, 0.2f, 0.88f), Edge);
            Fill(new Rect(r.x + 6, r.y + 6, size - 12, size - 12), new Color(0.22f, 0.34f, 0.2f, 0.9f));
            float k = (size - 12) / 200f;
            Vector2 C = new Vector2(r.center.x, r.center.y);
            foreach (var l in s.Landmarks)
                Fill(new Rect(C.x + l.X * k - 3, C.y - l.Y * k - 3, 6, 6), Edge);
            // Listening nodes: a small Vein-teal cross, so a mining stop is findable before the prompt appears.
            foreach (var n in s.Nodes)
            {
                float nx = C.x + n.X * k, ny = C.y - n.Y * k;
                var vein = new Color(0.35f, 0.95f, 0.9f, 1f);
                Fill(new Rect(nx - 3.5f, ny - 1f, 7f, 2f), vein);
                Fill(new Rect(nx - 1f, ny - 3.5f, 2f, 7f), vein);
            }
            foreach (var q in s.Quests)
            {
                if (q.Radius <= 0f) continue;
                float pulse = 4.5f + Mathf.Sin(Time.time * 4f) * 1.2f;
                float qx = C.x + q.X * k, qy = C.y - q.Y * k;
                Fill(new Rect(qx - pulse - 2f, qy - pulse - 2f, pulse * 2f + 4f, pulse * 2f + 4f), new Color(0.02f, 0.03f, 0.04f, 0.9f));
                Fill(new Rect(qx - pulse, qy - pulse, pulse * 2f, pulse * 2f), new Color(1f, 0.82f, 0.28f, 1f));
            }
            foreach (var kv in g.Ents)
            {
                var e = kv.Value;
                if (e.T == null || e.IsFx) continue;
                var wp = e.T.position;
                var p = new Vector2(C.x + wp.x * k, C.y - wp.z * k);
                if (e.IsMob) Fill(new Rect(p.x - 1.5f, p.y - 1.5f, 3, 3), new Color(0.95f, 0.25f, 0.25f));
                else if (e.IsNpc) Fill(new Rect(p.x - 2.5f, p.y - 2.5f, 5, 5), e.Marker == 1 || e.Marker == 2 ? new Color(1f, 0.9f, 0.2f) : new Color(0.9f, 0.9f, 0.9f));
                else if (e.Id != s.MyId) Fill(new Rect(p.x - 2, p.y - 2, 4, 4), ChargeCyan);
            }
            var me = g.MeEnt;
            if (me != null && me.T != null)
            {
                var p = new Vector2(C.x + me.T.position.x * k, C.y - me.T.position.z * k);
                Fill(new Rect(p.x - 3.5f, p.y - 3.5f, 7, 7), Color.black);
                Fill(new Rect(p.x - 2.5f, p.y - 2.5f, 5, 5), Color.white);
            }
        }

        // ------------------------------------------------------------ world map

        /// The whole zone at once (key M). The minimap only reaches a hundred steps; this shows every landmark,
        /// trader, listening node and quest ring in the zone, which is what a new player needs to find their way.
        static void WorldMap(GameBootstrap g)
        {
            var s = g.S;
            Fill(new Rect(0, 0, _w, 720), new Color(0f, 0f, 0f, 0.62f));
            float side = Mathf.Min(_w - 140f, 600f), top = 46f;
            var p = new Rect((_w - side) * 0.5f, top, side, side);
            Frame(p, new Color(0.03f, 0.12f, 0.14f, 0.97f), Edge);
            Text(new Rect(p.x + 22, p.y + 8, p.width - 120, 26), s.ZoneName, 19, GoldText, TextAnchor.UpperLeft, true);
            if (Button(new Rect(p.xMax - 108, p.y + 8, 88, 26), "Close")) s.ShowMap = false;
            Text(new Rect(p.x + 22, p.yMax - 26, p.width - 44, 20), "M closes   -   gold: landmark   white: people   red: beasts   teal: veins", 11, Dim, TextAnchor.UpperLeft, false, false, true);

            var m = new Rect(p.x + 18, p.y + 40, p.width - 36, p.height - 74);
            // The zone is drawn as a square patch of drowned land; 200 world units across, like the minimap.
            Fill(m, new Color(0.10f, 0.20f, 0.24f, 1f));
            Fill(new Rect(m.x + 6, m.y + 6, m.width - 12, m.height - 12), new Color(0.17f, 0.25f, 0.19f, 1f));
            float k = (m.width - 12f) / 200f;
            var C = new Vector2(m.center.x, m.center.y);
            var grid = new Color(0.85f, 0.92f, 0.85f, 0.07f);
            for (int i = -4; i <= 4; i++)
            {
                if (i == 0) continue;
                float gx = C.x + i * 25f * k, gy = C.y + i * 25f * k;
                Fill(new Rect(gx, m.y + 6, 1f, m.height - 12), grid);
                Fill(new Rect(m.x + 6, gy, m.width - 12, 1f), grid);
            }
            Fill(new Rect(C.x - 0.5f, m.y + 6, 1f, m.height - 12), new Color(1f, 1f, 1f, 0.12f));
            Fill(new Rect(m.x + 6, C.y - 0.5f, m.width - 12, 1f), new Color(1f, 1f, 1f, 0.12f));

            Vector2 OnMap(float x, float y) { return new Vector2(C.x + x * k, C.y - y * k); }
            bool InMap(Vector2 q) { return q.x > m.x + 8 && q.x < m.xMax - 8 && q.y > m.y + 8 && q.y < m.yMax - 8; }
            // Labels crowd in a trader row: keep them inside the map, on the side with room, and drop one rather
            // than overprint another. The dot stays, so nobody is lost, only unnamed.
            var labels = new List<Rect>();
            void Label(Vector2 q, string txt, Color c, int size)
            {
                const float w = 168f;
                bool right = q.x < m.center.x;
                var r = new Rect(right ? q.x + 7f : q.x - 7f - w, q.y - 8f, w, 16f);
                r.x = Mathf.Clamp(r.x, m.x + 4f, m.xMax - w - 4f);
                foreach (var o in labels) if (o.Overlaps(r)) return;
                labels.Add(r);
                Text(r, txt, size, c, right ? TextAnchor.UpperLeft : TextAnchor.UpperRight, false, false, true);
            }

            foreach (var l in s.Landmarks)
            {
                var q = OnMap(l.X, l.Y);
                if (!InMap(q)) continue;
                Fill(new Rect(q.x - 4, q.y - 4, 8, 8), new Color(1f, 0.84f, 0.34f, 1f));
                Fill(new Rect(q.x - 2, q.y - 2, 4, 4), new Color(0.06f, 0.08f, 0.08f, 1f));
                Label(q, l.Name, new Color(0.98f, 0.92f, 0.72f), 11);
            }
            foreach (var n in s.Nodes)
            {
                var q = OnMap(n.X, n.Y);
                if (!InMap(q)) continue;
                var vein = new Color(0.35f, 0.95f, 0.9f, 1f);
                Fill(new Rect(q.x - 4, q.y - 1, 8, 2), vein);
                Fill(new Rect(q.x - 1, q.y - 4, 2, 8), vein);
            }
            foreach (var q in s.Quests)
            {
                if (q.Radius <= 0f) continue;
                var qp = OnMap(q.X, q.Y);
                if (!InMap(qp)) continue;
                float pulse = 5f + Mathf.Sin(Time.time * 4f) * 1.2f;
                Fill(new Rect(qp.x - pulse - 1.5f, qp.y - pulse - 1.5f, pulse * 2f + 3f, pulse * 2f + 3f), new Color(0.05f, 0.06f, 0.05f, 0.9f));
                Fill(new Rect(qp.x - pulse, qp.y - pulse, pulse * 2f, pulse * 2f), new Color(1f, 0.82f, 0.28f, 1f));
            }
            foreach (var kv in g.Ents)
            {
                var e = kv.Value;
                if (e.T == null || e.IsFx) continue;
                var q = OnMap(e.T.position.x, e.T.position.z);
                if (!InMap(q)) continue;
                if (e.IsMob) Fill(new Rect(q.x - 1.5f, q.y - 1.5f, 3f, 3f), new Color(0.95f, 0.25f, 0.25f));
                else if (e.IsNpc)
                {
                    bool quest = e.Marker == 1 || e.Marker == 2;
                    Fill(new Rect(q.x - 3, q.y - 3, 6, 6), quest ? new Color(1f, 0.9f, 0.2f) : new Color(0.94f, 0.94f, 0.9f));
                    Label(q, e.Name, quest ? new Color(1f, 0.92f, 0.5f) : new Color(0.86f, 0.88f, 0.84f), 10);
                }
                else if (e.Id != s.MyId) Fill(new Rect(q.x - 2, q.y - 2, 4, 4), ChargeCyan);
            }
            var me = g.MeEnt;
            if (me != null && me.T != null)
            {
                var q = OnMap(me.T.position.x, me.T.position.z);
                // A short line out of the dot points where the body is facing: a dot alone cannot tell north from south.
                float yaw = me.T.eulerAngles.y * Mathf.Deg2Rad;
                var dir = new Vector2(Mathf.Sin(yaw), -Mathf.Cos(yaw));
                for (int i = 1; i <= 4; i++)
                    Fill(new Rect(q.x + dir.x * i * 3f - 1.5f, q.y + dir.y * i * 3f - 1.5f, 3f, 3f), new Color(1f, 1f, 1f, 0.75f));
                Fill(new Rect(q.x - 4, q.y - 4, 8, 8), Color.black);
                Fill(new Rect(q.x - 3, q.y - 3, 6, 6), Color.white);
            }
        }

        // ------------------------------------------------------------ hotbar

        static readonly Rect[] _barSlots = new Rect[HotbarLayout.Slots];

        /// Drop a skill dragged from the skills list or another hotbar slot. Releasing outside the bar cancels.
        static void ResolveBarDrag(GameBootstrap g)
        {
            var s = g.S;
            if (s.DragSkill == 0) return;
            // A screenshot may pin a skill in hand; do not let the release frame or a quiet mouse drop it.
            var dev = System.Environment.GetEnvironmentVariable("LEMURIAN_DRAG");
            if (!string.IsNullOrEmpty(dev) && dev.StartsWith("skill,")) return;
            var ev = Event.current;
            if (ev == null) return;
            if (ev.type != EventType.MouseUp)
            {
                if (ev.type != EventType.MouseDown && !Input.GetMouseButton(0)) { s.DragSkill = 0; s.DragBarFrom = -1; }
                return;
            }
            var m = Mouse();
            for (int i = 0; i < _barSlots.Length; i++)
                if (_barSlots[i].Contains(m)) { g.AssignBar(i, s.DragSkill); break; }
            s.DragSkill = 0; s.DragBarFrom = -1;
        }

        static void Hotbar(GameBootstrap g)
        {
            var s = g.S;
            float slot = 58f, gap = 8f;
            float total = HotbarLayout.Slots * slot + (HotbarLayout.Slots - 1) * gap;
            float x0 = _w * 0.5f - total * 0.5f, y0 = 720 - slot - 14;
            var barRect = new Rect(x0 - 6, y0 - 6, total + 12, slot + 12);
            _panels.Add(barRect);
            for (int i = 0; i < HotbarLayout.Slots; i++)
            {
                var r = new Rect(x0 + i * (slot + gap), y0, slot, slot);
                _barSlots[i] = r;
                if (s.DragSkill != 0 && r.Contains(Mouse())) Outline(r, new Color(1f, 0.86f, 0.45f, 0.8f), 1.5f);
                ushort id = i < g.Bar.Length ? g.Bar[i] : (ushort)0;
                SkillInfo? found = id != 0 ? s.SkillById(id) : null;
                if (!found.HasValue)
                {
                    Frame(r, new Color(0.05f, 0.06f, 0.08f, 0.72f), new Color(0.32f, 0.34f, 0.38f, 0.8f));
                    Text(r, "+", 20, new Color(1f, 1f, 1f, 0.22f), TextAnchor.MiddleCenter);
                    continue;
                }
                var sk = found.Value;
                bool locked = s.Me.Level < sk.Level;
                Frame(r, locked ? new Color(0.08f, 0.08f, 0.08f, 0.9f) : Panel, locked ? new Color(0.35f, 0.35f, 0.35f) : Edge);
                var icon = new Rect(r.x + 7, r.y + 5, r.width - 14, r.height - 24);
                var prevColor = GUI.color;
                GUI.color = locked ? new Color(0.3f, 0.3f, 0.3f, 1f) : Color.white;
                GUI.DrawTexture(icon, Icons.For(sk.Id));
                GUI.color = prevColor;
                if (i < 4) Text(new Rect(r.x + 4, r.y + 2, 20, 16), (i + 1).ToString(), 12, GoldText, TextAnchor.UpperLeft, true);
                Text(new Rect(r.x, r.yMax - 17, r.width, 16), locked ? "Lv " + sk.Level : sk.Name, 10, Color.white, TextAnchor.MiddleCenter);
                if (!locked && sk.Cost > 0 && s.Me.Resource < sk.Cost) Fill(r, new Color(0, 0, 0, 0.45f));
                if (s.CdEnd.TryGetValue(sk.Id, out var end) && end > Time.time && s.CdLen.TryGetValue(sk.Id, out var len) && len > 0f)
                {
                    float f = (end - Time.time) / len;
                    Fill(new Rect(r.x, r.y + r.height * (1f - f), r.width, r.height * f), new Color(0, 0, 0, 0.62f));
                    Text(r, (end - Time.time).ToString(end - Time.time < 10f ? "0.0" : "0"), 16, Color.white, TextAnchor.MiddleCenter, true);
                }
                if (sk.Cost > 0) Text(new Rect(r.xMax - 24, r.y + 2, 22, 14), sk.Cost.ToString(), 10, ChargeCyan, TextAnchor.UpperRight);
                if (sk.Rank > 1 && !locked) Text(new Rect(r.xMax - 22, r.yMax - 32, 20, 14), "R" + sk.Rank, 10, GoldText, TextAnchor.UpperRight, true);
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) g.UseBarSlot(i);
                if (Event.current.type == EventType.MouseDrag && r.Contains(Mouse()))
                { s.DragSkill = sk.Id; s.DragBarFrom = i; s.DragBag = -1; s.DragSlot = -1; }
            }
        }

        // ------------------------------------------------------------ log, channel, banners

        static bool _chatFocus;
        static GUIStyle _chatField;

        /// Called when the player presses Enter: the next OnGUI pass gives the chat field the keyboard.
        public static void OpenChat() { _chatFocus = true; }

        static void ChatBox(GameState s)
        {
            if (!s.ChatOpen) return;
            var r = new Rect(12, 720 - 22 - 150 - 36, 430, 30);
            Frame(r, new Color(0.03f, 0.05f, 0.07f, 0.96f), Edge);
            if (!string.IsNullOrEmpty(s.ChatNpcName))
                Text(new Rect(r.x, r.y - 20, r.width, 18), "Speaking with " + s.ChatNpcName, 12,
                    new Color(0.97f, 0.82f, 0.42f), TextAnchor.UpperLeft);
            if (_chatField == null) _chatField = new GUIStyle(GUI.skin.textField) { fontSize = 15, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(8, 8, 4, 4) };
            GUI.SetNextControlName("lemurian-chat");
            string txt = GUI.TextField(new Rect(r.x + 6, r.y + 4, r.width - 12, r.height - 8), s.ChatText, 120, _chatField);
            if (txt != s.ChatText) s.ChatText = txt;
            if (_chatFocus) { GUI.FocusControl("lemurian-chat"); _chatFocus = false; }
            Text(new Rect(r.xMax + 10, r.y + 6, 160, 20),
                string.IsNullOrEmpty(s.ChatNpcName) ? "Enter to send   Esc to close" : "Enter to ask   Esc to close", 11, Dim, TextAnchor.UpperLeft);
        }

        static void MessageLog(GameState s)
        {
            float y = 720 - 22 - 150;
            int n = 0;
            for (int i = s.Log.Count - 1; i >= 0 && n < 7; i--, n++)
            {
                var l = s.Log[i];
                float age = Time.time - l.Born;
                float a = age < 14f ? 1f : Mathf.Clamp01(1f - (age - 14f) / 5f);
                if (a <= 0f) continue;
                Color c = Dim;
                bool italic = false;
                switch (l.Kind)
                {
                    case 1: c = GoldText; break;
                    case 2: c = new Color(0.55f, 0.95f, 0.95f); italic = true; break;
                    case 3: c = new Color(0.5f, 1f, 0.55f); break;
                    case 4: c = new Color(1f, 0.55f, 0.4f); break;
                    case 5: c = new Color(0.88f, 0.93f, 1f); break;   // zone chat
                }
                c.a = a;
                Text(new Rect(12, y + (6 - n) * 22 - 6 * 22 + 6 * 22 - (6 - n) * 0, 420, 22), l.Text, 14, c, TextAnchor.UpperLeft, false, false, italic);
            }
        }

        static void ChannelBar(GameState s)
        {
            if (!s.Channeling) return;
            float f = 1f - (s.ChannelEnd - Time.time) / Mathf.Max(0.01f, s.ChannelEnd - s.ChannelStart);
            var r = new Rect(_w * 0.5f - 130, 720 - 120, 260, 18);
            Frame(r, Panel, Edge);
            Bar(new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4), f, new Color(0.55f, 0.75f, 1f));
            Text(new Rect(r.x, r.y - 22, r.width, 20), "Listening... hold still", 14, new Color(0.7f, 0.85f, 1f), TextAnchor.UpperCenter, false, false, true);
        }

        static void Banners(GameState s)
        {
            float t = Time.time - s.BannerT;
            if (t >= 0f && t < 4.5f)
            {
                float a = t < 0.6f ? t / 0.6f : t > 3.5f ? Mathf.Clamp01((4.5f - t) / 1f) : 1f;
                int cut = s.Banner.IndexOf(" (");
                string title = cut > 0 ? s.Banner.Substring(0, cut) : s.Banner;
                string sub = cut > 0 ? s.Banner.Substring(cut + 2).TrimEnd(')') : "";
                Text(new Rect(0, 120, _w, 50), title, 38, new Color(GoldText.r, GoldText.g, GoldText.b, a), TextAnchor.UpperCenter, true);
                if (sub.Length > 0) Text(new Rect(0, 168, _w, 30), sub, 20, new Color(0.85f, 0.9f, 0.9f, a), TextAnchor.UpperCenter, false, false, true);
            }
            float tt = Time.time - s.ToastT;
            if (tt >= 0f && tt < 3.2f)
            {
                float a = tt < 0.25f ? tt / 0.25f : tt > 2.4f ? Mathf.Clamp01((3.2f - tt) / 0.8f) : 1f;
                var c = s.ToastColor; c.a = a;
                Text(new Rect(0, 250, _w, 60), s.Toast, 44, c, TextAnchor.UpperCenter, true);
            }
        }

        static void HurtVignette(GameState s)
        {
            float t = Time.time - s.HurtT;
            if (t > 0.35f) return;
            float a = (1f - t / 0.35f) * 0.35f;
            var c = new Color(0.9f, 0.1f, 0.1f, a);
            float b = 60f;
            Fill(new Rect(0, 0, _w, b), c); Fill(new Rect(0, 720 - b, _w, b), c);
            Fill(new Rect(0, 0, b, 720), c); Fill(new Rect(_w - b, 0, b, 720), c);
        }

        static void DeathOverlay(GameState s)
        {
            Fill(new Rect(0, 0, _w, 720), new Color(0.25f, 0.02f, 0.02f, 0.5f));
            Text(new Rect(0, 270, _w, 60), "You fall.", 52, new Color(1f, 0.75f, 0.7f), TextAnchor.UpperCenter, true);
            Text(new Rect(0, 335, _w, 30), "The lamp of the reach carries you back in " + Mathf.CeilToInt(s.DeadUntil - Time.time) + "...", 20, Color.white, TextAnchor.UpperCenter, false, false, true);
        }

        // ------------------------------------------------------------ dialogue and panels

        static void DialoguePanel(GameBootstrap g)
        {
            var d = g.S.Dialogue;
            var r = new Rect(_w * 0.5f - 330, 330, 660, 300);
            Frame(r, new Color(0.04f, 0.05f, 0.07f, 0.94f), Edge, 2f);
            Text(new Rect(r.x + 20, r.y + 12, r.width - 40, 28), d.Speaker, 24, GoldText, TextAnchor.UpperLeft, true);
            Text(new Rect(r.x + 20, r.y + 42, r.width - 40, 20), d.Title, 14, Dim, TextAnchor.UpperLeft, false, false, true);
            Fill(new Rect(r.x + 20, r.y + 66, r.width - 40, 1.5f), Edge);
            var sb = new StringBuilder();
            foreach (var l in d.Lines) sb.Append(l).Append("\n\n");
            Text(new Rect(r.x + 24, r.y + 76, r.width - 48, 150), sb.ToString().TrimEnd(), 17, Color.white, TextAnchor.UpperLeft, false, true);
            if (!string.IsNullOrEmpty(d.Reward) && d.Action != 0 && d.Action != 3)
                Text(new Rect(r.x + 24, r.y + 228, r.width - 48, 22), d.Reward, 14, new Color(0.6f, 1f, 0.7f), TextAnchor.UpperLeft, true);
            if (d.Action == 1)
            {
                if (Button(new Rect(r.x + 24, r.yMax - 48, 230, 36), "Accept  [Enter]")) g.AcceptQuest();
                if (Button(new Rect(r.xMax - 154, r.yMax - 48, 130, 36), "Close  [Esc]")) g.CloseDialogue();
            }
            else if (d.Action == 3)
            {
                string[] labels = (d.Reward ?? "").Split('|');
                for (byte i = 0; i < labels.Length && i < 3; i++)
                    if (Button(new Rect(r.x + 24 + i * 250, r.yMax - 48, 236, 36), labels[i] + "  [" + (i + 1) + "]")) g.Choose(d.Quest, i);
            }
            else if (d.Action == 2)
            {
                if (Button(new Rect(r.x + 24, r.yMax - 48, 230, 36), "Complete  [Enter]")) g.TurnInQuest();
                if (Button(new Rect(r.xMax - 154, r.yMax - 48, 130, 36), "Later  [Esc]")) g.CloseDialogue();
            }
            else if (Button(new Rect(r.xMax - 154, r.yMax - 48, 130, 36), "Close  [Esc]")) g.CloseDialogue();
        }

        static Vector2 _invScroll;
        static readonly string[] SlotNames = { "Head", "Upper", "Lower", "Gloves", "Boots", "Weapon", "Shield", "Ring", "Ring", "Amulet", "Amulet" };

        static string Stats(ItemInfo it)
        {
            var sb = new StringBuilder();
            if (it.Hp > 0) sb.Append("+").Append(it.Hp).Append(" HP  ");
            if (it.Dmg > 0) sb.Append("+").Append(it.Dmg).Append(" DMG  ");
            if (it.Def > 0) sb.Append("+").Append(it.Def).Append(" DEF  ");
            if (it.Slot != 255) sb.Append("Lv").Append(it.Level);
            return sb.ToString();
        }

        static bool Usable(GameBootstrap g, ItemInfo it)
        {
            if (it.Slot == 255) return false;
            int cls = Mathf.Clamp(g.S.ChosenClass, 1, 8);
            return g.S.Me.Level >= it.Level && (it.Classes & (1 << (cls - 1))) != 0;
        }

        /// Whether the piece with this instance id is the one actually worn (definition ids would match a duplicate).
        static bool IsWorn(GameState s, uint uid)
        {
            foreach (var e in s.Equipped) if (e == uid) return true;
            return false;
        }

        /// The worn piece a candidate would go beside (rings and amulets compare with the first worn one).
        static ItemInfo WornAt(GameState s, byte slot, out bool have)
        {
            have = false;
            int idx = slot <= 6 ? slot : slot <= 8 ? (s.Equipped[7] != 0 ? 7 : 8) : (s.Equipped[9] != 0 ? 9 : 10);
            uint uid = idx < s.Equipped.Length ? s.Equipped[idx] : 0;
            if (uid == 0) return default(ItemInfo);
            foreach (var it in s.Items) if (it.Uid == uid) { have = true; return it; }
            return default(ItemInfo);
        }

        /// Signed change in HP, DMG and DEF against what is worn now, e.g. "+12 HP   -3 DEF".
        public static string CompareDelta(ItemInfo n, ItemInfo o) => Delta(n, o);

        static string Delta(ItemInfo n, ItemInfo o)
        {
            var sb = new StringBuilder();
            Diff(sb, "HP", n.Hp, o.Hp); Diff(sb, "DMG", n.Dmg, o.Dmg); Diff(sb, "DEF", n.Def, o.Def);
            return sb.ToString().TrimEnd();
        }

        static void Diff(StringBuilder sb, string label, int n, int o)
        {
            int d = n - o;
            if (d != 0) sb.Append(d > 0 ? "+" : "").Append(d).Append(' ').Append(label).Append("   ");
        }

        static void InventoryPanel(GameBootstrap g)
        {
            var s = g.S;
            var r = new Rect(_w - 430, 120, 416, 500);
            Frame(r, Panel, Edge, 2f);
            Text(new Rect(r.x + 16, r.y + 10, 300, 24), "Inventory  [I]   " + s.Items.Count + "/40", 18, GoldText, TextAnchor.UpperLeft, true);
            var view = new Rect(r.x + 10, r.y + 42, r.width - 20, r.height - 54);
            float rowH = 60f;
            var content = new Rect(0, 0, view.width - 18, Mathf.Max(view.height, s.Items.Count * rowH));
            _invScroll = GUI.BeginScrollView(view, _invScroll, content);
            if (s.Items.Count == 0) Text(new Rect(6, 4, 360, 40), "Nothing yet. Defeated enemies and quest-givers reward gear.", 14, Dim, TextAnchor.UpperLeft, false, true, true);
            float y = 0;
            foreach (var it in s.Items)
            {
                bool worn = IsWorn(s, it.Uid), usable = Usable(g, it);
                Color nameC = it.QuestItem ? new Color(0.5f, 0.85f, 1f) : worn ? new Color(0.5f, 1f, 0.6f) : GoldText;
                Text(new Rect(6, y, 300, 22), it.Name + (it.Count > 1 ? "  x" + it.Count : ""), 15, nameC, TextAnchor.UpperLeft, true);
                Text(new Rect(6, y + 20, 300, 18), (it.Slot == 255 ? "Quest item" : SlotLabel(it.Slot)) + (it.Slot != 255 ? "   " + Stats(it) : ""), 12, usable || it.Slot == 255 ? Dim : new Color(1f, 0.5f, 0.4f));
                Text(new Rect(6, y + 36, 300, 20), it.Desc, 11, new Color(0.6f, 0.65f, 0.67f), TextAnchor.UpperLeft, false, false, true);
                if (it.Slot != 255)
                {
                    var br = new Rect(content.width - 84, y + 8, 78, 28);
                    if (worn) Text(br, "Worn", 14, new Color(0.5f, 1f, 0.6f), TextAnchor.MiddleCenter, true);
                    else if (usable) { if (Button(br, "Equip")) g.EquipItem(it.Uid); }
                    else Text(br, it.Level > s.Me.Level ? "Lv " + it.Level : "Not usable", 12, new Color(1f, 0.5f, 0.4f), TextAnchor.MiddleCenter);
                }
                Fill(new Rect(4, y + rowH - 3, content.width - 8, 1f), new Color(1f, 1f, 1f, 0.08f));
                y += rowH;
            }
            GUI.EndScrollView();
        }

        static string SlotLabel(byte slot) { return slot <= 6 ? SlotNames[slot] : slot == 7 ? "Ring" : slot == 9 ? "Amulet" : "-"; }

        static void EquipmentPanel(GameBootstrap g)
        {
            var s = g.S;
            // Below the vitals bar, ending just above the bag bar: the whole sheet fits without clipping.
            var r = new Rect(14, 120, 400, 592);
            Frame(r, Panel, Edge, 2f);
            Text(new Rect(r.x + 16, r.y + 8, 300, 24), "Equipment  [C]", 18, GoldText, TextAnchor.UpperLeft, true);
            // The twelfth slot is not worn: a medallion beside the sheet opens the Penjaga's panel.
            if (s.SpiritKnown)
            {
                var mb = new Rect(r.xMax - 112, r.y + 6, 96, 24);
                byte rank = s.Spirit != null ? s.Spirit.Rank : (byte)0;
                Fill(new Rect(mb.x + 4, mb.y + 8, 8, 8), SpiritCol(rank));
                if (Button(new Rect(mb.x + 16, mb.y, mb.width - 16, mb.height), "Spirit")) g.ToggleSpirit();
            }
            int hp = 0, dmg = 0, def = 0;
            float y = r.y + 36;
            ItemInfo pulled = default(ItemInfo); bool pulling = s.DragBag >= 0 && s.DragBag < s.Items.Count;
            if (pulling) pulled = s.Items[s.DragBag];
            for (int i = 0; i < _equipLive.Length; i++) _equipLive[i] = false;
            for (int slot = 0; slot < 11; slot++)
            {
                uint uid = slot < s.Equipped.Length ? s.Equipped[slot] : 0;
                ItemInfo item = default(ItemInfo); bool have = false;
                if (uid != 0) foreach (var it in s.Items) if (it.Uid == uid) { item = it; have = true; break; }
                if (slot == 6 && !WearingKnife(s)) { Text(new Rect(r.x + 16, y, 120, 22), "Shield", 13, new Color(0.4f, 0.4f, 0.42f)); Text(new Rect(r.x + 100, y, 280, 22), "(only with a knife)", 12, new Color(0.4f, 0.4f, 0.42f), TextAnchor.UpperLeft, false, false, true); y += 32; continue; }
                var row = new Rect(r.x + 12, y, r.width - 24, 30);
                _equipDrop[slot] = row; _equipLive[slot] = true;
                if (pulling && ItemFitsSlot(pulled.Slot, slot))
                {
                    Fill(row, new Color(1f, 0.86f, 0.45f, 0.10f));
                    Outline(row, new Color(1f, 0.86f, 0.45f, 0.6f));
                }
                Text(new Rect(r.x + 16, y, 80, 22), SlotNames[slot], 13, new Color(0.65f, 0.72f, 0.75f), TextAnchor.UpperLeft, true);
                if (have)
                {
                    byte gr = s.GradeAt(0, slot);
                    hp += GradeVal(s, item.Hp, gr); dmg += GradeVal(s, item.Dmg, gr); def += GradeVal(s, item.Def, gr);
                    Text(new Rect(r.x + 100, y - 2, 230, 22), item.Name + (gr > 0 ? "  +" + gr : ""), 14, gr > 0 ? GradeGold(gr) : GoldText, TextAnchor.UpperLeft, true);
                    Text(new Rect(r.x + 100, y + 14, 250, 18), StatsAt(s, item, gr), 11, Dim);
                    if (Button(new Rect(r.xMax - 66, y, 52, 24), "x")) g.UnequipSlot((byte)slot);
                }
                else Text(new Rect(r.x + 100, y, 250, 22), "empty", 13, new Color(0.4f, 0.42f, 0.45f), TextAnchor.UpperLeft, false, false, true);
                // A worn piece can be pulled off the row and dropped on an open bag window.
                if (have && Event.current.type == EventType.MouseDown && row.Contains(Mouse())
                    && !new Rect(r.xMax - 66, y, 52, 24).Contains(Mouse()))
                { s.DragSlot = slot; s.DragBag = -1; }
                Fill(new Rect(r.x + 12, y + 30, r.width - 24, 1f), new Color(1f, 1f, 1f, 0.07f));
                y += 32;
            }
            Fill(new Rect(r.x + 12, y + 2, r.width - 24, 1.5f), Edge);
            Text(new Rect(r.x + 16, y + 8, r.width - 32, 20), "Gear: +" + hp + " HP    +" + dmg + " DMG    +" + def + " DEF", 14, new Color(0.6f, 1f, 0.7f), TextAnchor.UpperLeft, true);
            if (s.SetPieces >= 2)
            {
                string pays = (s.SetHpPct > 0 ? "   +" + s.SetHpPct + "% HP" : "") + (s.SetDmgPct > 0 ? "   +" + s.SetDmgPct + "% DMG" : "") + (s.SetDefPct > 0 ? "   +" + s.SetDefPct + "% DEF" : "");
                Text(new Rect(r.x + 16, y + 26, r.width - 32, 20), s.SetFamily + " set: " + s.SetPieces + " pieces" + pays, 13, new Color(0.9f, 0.78f, 0.42f), TextAnchor.UpperLeft, true);
            }
            // Weapon mastery: trained by kills with that weapon type; sets of Lv 6+ need mastery 3, Lv 11+ need 7.
            float my = y + 48;
            Text(new Rect(r.x + 16, my, r.width - 32, 20), "Weapon mastery", 14, GoldText, TextAnchor.UpperLeft, true);
            for (int t = 0; t < 8; t++)
            {
                uint pts = t < s.Mastery.Length ? s.Mastery[t] : 0;
                int lv = GameState.MasteryLevel(pts);
                float into = pts - 10f * lv * lv, span = 10f * (2 * lv + 1);
                float yy = my + 20 + t * 15;
                Text(new Rect(r.x + 16, yy, 70, 15), GameState.WeaponTypes[t], 12, new Color(0.65f, 0.72f, 0.75f), TextAnchor.UpperLeft, true);
                Text(new Rect(r.x + 86, yy, 40, 15), "Lv " + lv, 12, Color.white, TextAnchor.UpperLeft, true);
                Bar(new Rect(r.x + 130, yy + 3, r.width - 150, 8), Mathf.Clamp01(into / span), new Color(0.35f, 0.75f, 0.85f));
            }
            if (s.SpiritOpen) SpiritPanel(g);
        }

        static bool WearingKnife(GameState s)
        {
            uint uid = s.Equipped.Length > 5 ? s.Equipped[5] : 0;
            if (uid == 0) return false;
            foreach (var it in s.Items) if (it.Uid == uid) return it.WType == 0;
            return false;
        }

        static void QuestPanel(GameBootstrap g)
        {
            var s = g.S;
            var r = new Rect(s.ShowEquipment ? 430f : 14f, 250, 340, 300);
            Frame(r, Panel, Edge, 2f);
            Text(new Rect(r.x + 14, r.y + 8, 200, 24), "Quest Log  [L]", 18, GoldText, TextAnchor.UpperLeft, true);
            float y = r.y + 40;
            if (s.Quests.Count == 0) Text(new Rect(r.x + 14, y, 300, 22), "No active quests.", 14, Dim);
            foreach (var q in s.Quests)
            {
                Text(new Rect(r.x + 14, y, 310, 22), q.Title, 16, q.Status == 1 ? new Color(0.5f, 1f, 0.6f) : GoldText, TextAnchor.UpperLeft, true);
                Text(new Rect(r.x + 14, y + 22, 312, 40), QuestLine(g, q), 13, Color.white, TextAnchor.UpperLeft, false, true);
                y += 62;
            }
        }

        static GUIStyle _btnS;
        static void HelpPanel(GameBootstrap g)
        {
            var r = new Rect(_w * 0.5f - 250, 96, 500, 572);
            Frame(r, new Color(0.04f, 0.05f, 0.07f, 0.94f), Edge, 2f);
            Text(new Rect(r.x, r.y + 12, r.width, 30), "How to play", 24, GoldText, TextAnchor.UpperCenter, true);
            string[] rows =
            {
                "W A S D          move (relative to the camera)",
                "Right mouse drag / arrows  orbit camera   Scroll  zoom",
                "Q / E            turn the camera left / right",
                "X  or  Stance button     relaxed (weapon away) / combat",
                "Left click       select a target or talk to an NPC",
                "Tab              select the nearest enemy",
                "1  2  3          your three base-job skills (all open at Lv1)",
                "Space            cast your first attack skill",
                "4  or  H         Jamu (heal)",
                "F                talk to NPC / use a core or hearth",
                "Z / B / G        hormat / wave / cheer",
                "O                options (view distance, shadows, FOV, volume)",
                "Y                auto-potion macro (HP / FP / Energy thresholds)",
                "K                skills window (ranks and progress)",
                "Enter / Esc      accept in dialogue / close",
                "I  C  L          inventory / equipment / quest log",
                "P                invite the selected player to your party",
                "Y / N            accept / decline a party invite   Backspace  leave",
            };
            float y = r.y + 54;
            foreach (var row in rows) { Text(new Rect(r.x + 30, y, r.width - 60, 22), row, 15, Color.white); y += 24; }
            // Camera presets and stance live here, not on a panel over the world: the view stays clear while playing.
            if (_btnS == null)
            {
                LoadFonts();
                _btnS = new GUIStyle(GUI.skin.button) { fontSize = 13, fontStyle = _bodyBold != null ? FontStyle.Normal : FontStyle.Bold, font = _bodyBold };
                _btnS.normal.textColor = GoldText; _btnS.hover.textColor = Color.white; _btnS.active.textColor = Color.white;
            }
            Text(new Rect(r.x + 30, y + 2, 40, 22), "View", 15, GoldText);
            string[] views = { "Back", "Front", "Left", "Right", "Top", "Reset" };
            for (int i = 0; i < 6; i++)
                if (GUI.Button(new Rect(r.x + 76 + i * 60, y, 56, 24), views[i], _btnS)) g.SetView(i == 5 ? 5 : i);
            y += 34;
            if (GUI.Button(new Rect(r.x + 30, y, 140, 24), g.S.Combat ? "Combat [X]" : "Relaxed [X]", _btnS)) g.S.Combat = !g.S.Combat;
            Text(new Rect(r.x, r.yMax - 40, r.width, 24), "Find the quest-giver marked (!)    Press F1 to close", 14, new Color(0.6f, 1f, 0.8f), TextAnchor.UpperCenter, false, false, true);
        }

        // ------------------------------------------------------------ world-anchored labels

        static float LabelHeight(ushort kind, bool npc)
        {
            if (npc) return 2.7f;
            switch (kind) { case 8: return 11f; case 3: return 4.4f; case 7: return 3.6f; case 6: return 2.8f; case 4: return 2.6f; case 5: return 1.9f; default: return 1.4f; }
        }

        static void WorldLabels(GameBootstrap g)
        {
            var s = g.S;
            var cam = g.Cam;
            if (cam == null) return;
            var me = g.MeEnt;
            foreach (var kv in g.Ents)
            {
                var e = kv.Value;
                if (e.T == null || e.IsFx || !e.Go.activeSelf) continue;
                float dist = me != null && me.T != null ? Vector3.Distance(me.T.position, e.T.position) : 0f;
                if (!e.IsMob && !e.IsNpc)
                {
                    // players (you and others): only HP over the head
                    if (dist > 40f || e.MaxHp == 0) continue;
                    if (!ToGui(cam, e.T.position + Vector3.up * 2.35f, out var pp)) continue;
                    Bar(new Rect(pp.x - 30, pp.y - 6, 60, 6), (float)e.Hp / e.MaxHp, HpRed);
                    if (e.Id != s.MyId)
                    {
                        string who; if (!g.S.Names.TryGetValue(e.Id, out who) || string.IsNullOrEmpty(who)) who = "Sailor";
                        TextOutlined(new Rect(pp.x - 100, pp.y - 26, 200, 20), who + "  Lv" + e.Level, 13, new Color(0.78f, 0.97f, 1f), TextAnchor.UpperCenter, true);
                    }
                    continue;
                }
                if (e.Id == s.MyId) continue;
                if (e.IsMob)
                {
                    bool boss = g.MobIsBoss(e.Kind);
                    if (dist > (boss ? 60f : 26f)) continue;
                    if (!ToGui(cam, e.T.position + Vector3.up * LabelHeight(e.Kind, false), out var p)) continue;
                    bool show = s.Target == e.Id || e.Hp < e.MaxHp || dist < 14f || boss;
                    if (!show) continue;
                    TextOutlined(new Rect(p.x - 100, p.y - 28, 200, 22), g.MobName(e.Kind) + "  Lv" + e.Level, boss ? 17 : 13, boss ? new Color(1f, 0.5f, 0.65f) : LevelColor(s.Me.Level, e.Level), TextAnchor.UpperCenter, true);
                    if (e.Hp < e.MaxHp || s.Target == e.Id)
                        Bar(new Rect(p.x - 32, p.y - 8, 64, 7), e.MaxHp == 0 ? 0 : (float)e.Hp / e.MaxHp, HpRed);
                }
                else if (e.IsNpc)
                {
                    if (dist > 34f) continue;
                    if (!ToGui(cam, e.T.position + Vector3.up * LabelHeight(0, true), out var p)) continue;
                    TextOutlined(new Rect(p.x - 110, p.y - 22, 220, 22), e.Name, 15, GoldText, TextAnchor.UpperCenter, true);
                    if (dist < 12f) TextOutlined(new Rect(p.x - 110, p.y - 5, 220, 18), e.Name == "" ? "" : g.NpcTitle(e.Id), 11, new Color(0.78f, 0.78f, 0.74f), TextAnchor.UpperCenter, false, false, true);
                    if (e.Marker != 0)
                    {
                        string glyph = e.Marker == 1 ? "!" : e.Marker == 2 ? "?" : "...";
                        Color mc = e.Marker == 3 ? new Color(0.7f, 0.7f, 0.7f) : new Color(1f, 0.9f, 0.2f);
                        float bob = Mathf.Sin(Time.time * 3f) * 3f;
                        Text(new Rect(p.x - 30, p.y - 56 + bob, 60, 40), glyph, e.Marker == 3 ? 28 : 40, mc, TextAnchor.UpperCenter, true);
                    }
                }
                else
                {
                    if (dist > 30f) continue;
                    if (!ToGui(cam, e.T.position + Vector3.up * 2.6f, out var p)) continue;
                    string who; if (!g.S.Names.TryGetValue(e.Id, out who) || string.IsNullOrEmpty(who)) who = "Sailor";
                    TextOutlined(new Rect(p.x - 100, p.y - 16, 200, 20), who + "  Lv" + e.Level, 13, new Color(0.78f, 0.97f, 1f), TextAnchor.UpperCenter, true);
                }
            }
            // Floating combat text.
            for (int i = s.Floats.Count - 1; i >= 0; i--)
            {
                var f = s.Floats[i];
                float age = Time.time - f.Born;
                if (age > 1.1f) { s.Floats.RemoveAt(i); continue; }
                if (!ToGui(cam, f.Pos + Vector3.up * (age * 1.6f), out var p)) continue;
                var c = f.C; c.a = 1f - Mathf.Clamp01((age - 0.6f) / 0.5f);
                Text(new Rect(p.x - 60, p.y - 20, 120, 30), f.Text, Mathf.RoundToInt(20 * f.Size), c, TextAnchor.UpperCenter, true);
            }
        }
    }
}
