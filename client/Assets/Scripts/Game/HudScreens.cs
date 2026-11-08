using UnityEngine;

namespace Lemurian
{
    /// Title, people, character check, creator and story screens (docs/design/character-flow.md). One screen at a time.
    public static partial class Hud
    {
        static readonly string[] RaceName = { "ATLANTEANS", "GARUDHAR" };
        static readonly string[] RaceTag = { "the Forged", "the Highborn" };
        static readonly string[] RaceBlurb =
        {
            "A golden empire of engineers and merchants. Crystal reactors, rail weapons and spirit-bound machines. Proud, haunted by what they built.",
            "Warrior clans of the volcano highlands. Fire, wind and sworn oaths, and a forge that burns the living mountain's own heat.",
        };
        static readonly string[] RaceZone = { "Kemuning Reach, the Drowned Gate", "Ash Peak Reach, the Cinder Straits" };
        static readonly Color[] RaceCol = { new Color(0.45f, 0.9f, 0.95f), new Color(1f, 0.6f, 0.3f) };
        static readonly string[] StepNames = { "Choose your job", "Body", "Face and hair", "Review" };
        static readonly string[][] IntroText =
        {
            new[]
            {
                "Hesperidha, the golden city, drowned in a single night. The Deep Lattice that fed its engines had cracked the ice of the world, and the sea answered.",
                "You are one of the Forged: born of the Houses, raised on crystal and rail. Now the reactors are failing, the Houses are in pieces, and every harbour wants to know who is to blame.",
                "You wake on the steps of the Drowned Gate. The lights are still on. Someone is waiting for you.",
            },
            new[]
            {
                "When the sea rose, the Garudhar kept to the high places. Wirakan, warchief of Ash Peak, read the flood in the shaking of his own mountain, and the golden courts did not listen.",
                "The sea took the lowlands. Refugee ships were turned away from these shores, fire-oaths were sworn, and the borders closed.",
                "You are Garudhar, a child of the highlands. At the Straits, two peoples are fighting over a slab of crystal that glows like your oath-fire. Wirakan wants you at the ash rim.",
            },
        };

        static GUIStyle _btnBig;
        static bool BigButton(Rect r, string label, bool primary = true, bool enabled = true)
        {
            if (_btnBig == null) { LoadFonts(); _btnBig = new GUIStyle(GUI.skin.button) { fontSize = 20, fontStyle = _title != null ? FontStyle.Normal : FontStyle.Bold, font = _title }; _btnBig.normal.textColor = GoldText; _btnBig.hover.textColor = Color.white; _btnBig.active.textColor = Color.white; }
            var o = GUI.color;
            GUI.color = primary ? new Color(1f, 0.92f, 0.65f, enabled ? 1f : 0.4f) : new Color(1f, 1f, 1f, enabled ? 0.85f : 0.35f);
            bool hit = GUI.Button(r, label, _btnBig) && enabled;
            GUI.color = o;
            return hit;
        }

        static void Veil(float y, float h, float a0, float a1)
        {
            if (y + h >= 719f) h = Mathf.Max(h, Screen.height / _scale - y);
            int n = 12;
            for (int i = 0; i < n; i++) Fill(new Rect(0, y + h * i / n, _w, h / n + 1f), new Color(0.01f, 0.02f, 0.03f, Mathf.Lerp(a0, a1, i / (n - 1f))));
        }

        static Vector2? _devMouse; static bool _devMouseRead;

        /// The GUI cursor in virtual canvas units. `LEMURIAN_MOUSE="x,y"` pins it for screenshots of hover-only UI (tooltips).
        static Vector2 Mouse()
        {
            if (!_devMouseRead)
            {
                _devMouseRead = true;
                var v = System.Environment.GetEnvironmentVariable("LEMURIAN_MOUSE");
                if (!string.IsNullOrEmpty(v))
                {
                    var p = v.Split(',');
                    float x, y;
                    if (p.Length == 2 && float.TryParse(p[0], out x) && float.TryParse(p[1], out y)) _devMouse = new Vector2(x, y);
                }
            }
            return _devMouse ?? Event.current.mousePosition;
        }

        public static void Screens(GameBootstrap g)
        {
            var s = g.S;
            if (s.ChosenClass != 0 && s.Scr == GameState.Screen.Play)
            {
                Fill(new Rect(0, 0, _w, 720), new Color(0.02f, 0.04f, 0.06f, 1f));
                Text(new Rect(0, 300, _w, 30), s.Status, 20, Color.white, TextAnchor.UpperCenter);
                Text(new Rect(0, 340, _w, 30), GameBootstrap.ClassName(s.ChosenClass) + "  -  " + (s.ChosenClass >= 4 ? "Ash Peak Reach" : "Kemuning Reach"), 16, new Color(0.5f, 0.6f, 0.62f), TextAnchor.UpperCenter);
                return;
            }
            switch (s.Scr)
            {
                case GameState.Screen.Title: TitleScreen(g); break;
                case GameState.Screen.Race: RaceScreen(g); break;
                case GameState.Screen.Check: CheckScreen(g); break;
                case GameState.Screen.Creator: CreatorScreen(g); break;
                case GameState.Screen.Intro: IntroScreen(g); break;
            }
        }

        // ------------------------------------------------------------ title

        static void TitleScreen(GameBootstrap g)
        {
            Veil(0, 220, 0.75f, 0f);
            Veil(470, 250, 0f, 0.85f);
            Text(new Rect(0, 30, _w, 80), "LEMURIAN", 72, GoldText, TextAnchor.UpperCenter, true);
            Text(new Rect(0, 108, _w, 30), "The Drowning of Sundara", 22, Dim, TextAnchor.UpperCenter, false, false, true);
            AccountChip(g);
            if (_authMode != 0) { AuthDialog(g); return; }
            if (BigButton(new Rect(_w * 0.5f - 130, 540, 260, 58), "PLAY")) g.GoRace();
            if (g.S.AccountEmail.Length == 0)
            {
                if (BigButton(new Rect(_w * 0.5f - 130, 612, 126, 40), "Sign in", false)) { _authMode = 1; g.S.AuthMsg = ""; }
                if (BigButton(new Rect(_w * 0.5f + 4, 612, 126, 40), "Register", false)) { _authMode = 2; g.S.AuthMsg = ""; }
                Text(new Rect(0, 664, _w, 24), "No account needed to play: your character is saved on this device.", 13, new Color(0.55f, 0.62f, 0.65f), TextAnchor.UpperCenter);
            }
            else Text(new Rect(0, 612, _w, 24), "Your characters are saved to your account.", 13, new Color(0.55f, 0.62f, 0.65f), TextAnchor.UpperCenter);
        }

        // ------------------------------------------------------------ people

        static void RaceScreen(GameBootstrap g)
        {
            var s = g.S;
            Veil(0, 150, 0.8f, 0f);
            Veil(330, 390, 0f, 0.92f);
            Text(new Rect(0, 28, _w, 40), "Choose your people", 34, Color.white, TextAnchor.UpperCenter, true);
            Text(new Rect(0, 72, _w, 24), "Each people begins in its own land, with its own story.", 15, Dim, TextAnchor.UpperCenter, false, false, true);
            var mp = Mouse(); int hover = -1;
            // Four peoples in the lore; the slice builds two. Order on screen: Lemurian, Atlantean, Garudhar, Nagari.
            string[] names = { "LEMURIANS", "ATLANTEANS", "GARUDHAR", "NAGARI" };
            string[] tags = { "the Resonant", "the Forged", "the Highborn", "the Deepwarden" };
            string[] blurbs =
            {
                "Temple-cities of the western seas. Song, spirit and healing; echo-spirits answer their call. Pale blue-silver skin and glowing marks.",
                RaceBlurb[0],
                RaceBlurb[1],
                "Serpentine guardians of the Veins, thought extinct. Tide, venom and regeneration. Scales, coral and a patient anger.",
            };
            int[] playable = { -1, 0, 1, -1 };                 // index into the built peoples, -1 = coming soon
            Color[] cols = { new Color(0.65f, 0.8f, 1f), RaceCol[0], RaceCol[1], new Color(0.4f, 0.85f, 0.6f) };
            float gap = 14f, pw = Mathf.Min(290f, (_w - 60f - 3 * gap) / 4f), x0 = (_w - (4 * pw + 3 * gap)) * 0.5f;
            for (int i = 0; i < 4; i++)
            {
                var panel = new Rect(x0 + i * (pw + gap), 430, pw, 250);
                bool on = playable[i] >= 0;
                if (panel.Contains(mp) && on) hover = playable[i];
                Frame(panel, new Color(0.04f, 0.06f, 0.08f, on ? 0.84f : 0.7f), hover == playable[i] && on ? cols[i] : Edge, hover == playable[i] && on ? 3f : 1.2f);
                var tc = on ? cols[i] : new Color(cols[i].r, cols[i].g, cols[i].b, 0.5f);
                Text(new Rect(panel.x + 14, panel.y + 10, panel.width - 28, 28), names[i], 21, tc, TextAnchor.UpperLeft, true);
                Text(new Rect(panel.x + 14, panel.y + 38, panel.width - 28, 20), tags[i], 13, Dim, TextAnchor.UpperLeft, false, false, true);
                Text(new Rect(panel.x + 14, panel.y + 62, panel.width - 28, 110), blurbs[i], 12, on ? Color.white : new Color(1, 1, 1, 0.55f), TextAnchor.UpperLeft, false, true);
                if (on) { if (BigButton(new Rect(panel.x + 14, panel.yMax - 58, panel.width - 28, 44), "BECOME " + (playable[i] == 0 ? "ATLANTEAN" : "GARUDHAR"))) g.PickRace(playable[i]); }
                else Text(new Rect(panel.x + 14, panel.yMax - 54, panel.width - 28, 36), "Coming soon", 18, new Color(1f, 1f, 1f, 0.4f), TextAnchor.MiddleCenter, true);
            }
            if (hover < 0 && mp.y > 110 && mp.y < 420) hover = mp.x < _w * 0.5f ? 0 : 1;
            g.Stage?.SetHoverHero(hover);
            if (BigButton(new Rect(24, 24, 110, 38), "< Back", false)) g.GoTitle();
        }

        // ------------------------------------------------------------ character check

        static void CheckScreen(GameBootstrap g)
        {
            var s = g.S;
            Veil(0, 120, 0.8f, 0f);
            if (s.Checking || !s.ExistsKnown)
            {
                Veil(480, 240, 0f, 0.85f);
                Text(new Rect(0, 560, _w, 30), string.IsNullOrEmpty(s.CheckMsg) ? "Looking for your character..." : s.CheckMsg, 20, Color.white, TextAnchor.UpperCenter, true);
                if (!s.Checking && BigButton(new Rect(_w * 0.5f - 110, 610, 220, 46), "Try again")) g.PickRace(s.Race);
                if (BigButton(new Rect(24, 24, 110, 38), "< Back", false)) g.GoRace();
                return;
            }
            // A character exists: its card on the right, the hero on the left.
            var p = new Rect(_w - 480, 110, 440, 500);
            Frame(p, new Color(0.04f, 0.06f, 0.08f, 0.86f), Edge, 2f);
            int race = s.ExistsClass >= 4 ? 1 : 0;
            Text(new Rect(p.x + 24, p.y + 18, p.width - 48, 26), "Welcome back", 16, Dim, TextAnchor.UpperLeft, true);
            Text(new Rect(p.x + 24, p.y + 46, p.width - 48, 40), GameBootstrap.ClassName(s.ExistsClass), 32, RaceCol[race], TextAnchor.UpperLeft, true);
            Text(new Rect(p.x + 24, p.y + 92, p.width - 48, 24), RaceName[race] + "  -  Level " + s.ExistsLevel, 17, Color.white, TextAnchor.UpperLeft, true);
            Text(new Rect(p.x + 24, p.y + 124, p.width - 48, 24), RaceZone[race], 14, Dim, TextAnchor.UpperLeft);
            Text(new Rect(p.x + 24, p.y + 170, p.width - 48, 60), "Your character is saved. Enter the world where you left it.", 14, Dim, TextAnchor.UpperLeft, false, true);
            if (BigButton(new Rect(p.x + 24, p.y + 330, p.width - 48, 62), "ENTER THE WORLD")) g.EnterExisting();
            if (!s.ConfirmDelete)
            {
                if (BigButton(new Rect(p.x + 24, p.y + 410, p.width - 48, 40), "Delete character", false)) s.ConfirmDelete = true;
            }
            else
            {
                Text(new Rect(p.x + 24, p.y + 398, p.width - 48, 22), "Delete it for good? This cannot be undone.", 13, new Color(1f, 0.6f, 0.5f), TextAnchor.UpperLeft);
                if (BigButton(new Rect(p.x + 24, p.y + 424, 190, 40), "Yes, delete")) g.DeleteCharacter();
                if (BigButton(new Rect(p.x + 226, p.y + 424, 190, 40), "Keep", false)) s.ConfirmDelete = false;
            }
            if (BigButton(new Rect(24, 24, 110, 38), "< Back", false)) g.GoRace();
        }

        // ------------------------------------------------------------ creator

        static int Segment(Rect r, string[] names, int sel)
        {
            float w = r.width / names.Length;
            for (int i = 0; i < names.Length; i++)
            {
                var b = new Rect(r.x + i * w + 1, r.y, w - 2, r.height);
                Fill(b, i == sel ? new Color(0.85f, 0.62f, 0.25f, 0.95f) : new Color(1f, 1f, 1f, 0.09f));
                Text(b, names[i], 12, i == sel ? Color.black : Color.white, TextAnchor.MiddleCenter, false, false, false);
                if (GUI.Button(b, GUIContent.none, GUIStyle.none)) sel = i;
            }
            return sel;
        }

        static int Swatches(float x, float y, Color[] cols, int sel1, int perRow, float size, float gap = 6f)
        {
            for (int i = 0; i < cols.Length; i++)
            {
                var b = new Rect(x + (i % perRow) * (size + gap), y + (i / perRow) * (size + gap), size, size);
                if (i + 1 == sel1) Fill(new Rect(b.x - 3, b.y - 3, b.width + 6, b.height + 6), GoldText);
                Fill(b, cols[i]);
                if (GUI.Button(b, GUIContent.none, GUIStyle.none)) sel1 = i + 1;
            }
            return sel1;
        }

        static void CreatorScreen(GameBootstrap g)
        {
            var s = g.S; int race = s.Race;
            var p = new Rect(_w - 480, 60, 440, 600);
            Veil(0, 90, 0.7f, 0f);
            Frame(p, new Color(0.04f, 0.06f, 0.08f, 0.88f), Edge, 2f);
            Text(new Rect(p.x + 22, p.y + 14, p.width - 44, 22), "Step " + (s.Step + 1) + " of 4", 13, Dim, TextAnchor.UpperLeft, true);
            Text(new Rect(p.x + 22, p.y + 36, p.width - 44, 34), StepNames[s.Step], 26, RaceCol[race], TextAnchor.UpperLeft, true);
            for (int i = 0; i < 4; i++) Fill(new Rect(p.x + 22 + i * 100, p.y + 78, 92, 4), i <= s.Step ? RaceCol[race] : new Color(1, 1, 1, 0.15f));
            float y = p.y + 100;
            var app = s.PickApp; bool changed = false;
            if (s.Step == 0)
            {
                for (int i = 0; i < 3; i++)
                {
                    ushort cls = (ushort)(race * 3 + i + 1);
                    var card = new Rect(p.x + 22, y + i * 134, p.width - 44, 124);
                    bool on = s.PickClass == cls;
                    Frame(card, on ? new Color(0.14f, 0.16f, 0.20f, 0.98f) : new Color(0.07f, 0.09f, 0.11f, 0.9f), on ? GoldText : Edge, on ? 3f : 1.2f);
                    var c = ClassCards[cls - 1];
                    Text(new Rect(card.x + 14, card.y + 8, card.width - 28, 28), c[0], 20, on ? GoldText : Color.white, TextAnchor.UpperLeft, true);
                    Text(new Rect(card.x + 14, card.y + 38, card.width - 28, 22), c[1], 13, Dim, TextAnchor.UpperLeft);
                    for (int k = 0; k < 3; k++)
                        Text(new Rect(card.x + 14 + k * 132, card.y + 72, 130, 40), "Lv1\n" + c[2 + k], 12, RaceCol[race], TextAnchor.UpperLeft, false, true);
                    if (GUI.Button(card, GUIContent.none, GUIStyle.none) && !on) { s.PickClass = cls; changed = true; }
                }
            }
            else if (s.Step == 1)
            {
                Text(new Rect(p.x + 22, y, 300, 22), "Gender", 15, GoldText, TextAnchor.UpperLeft, true);
                bool femaleOk = VrmBody.Has((race == 0 ? "Atlantean" : "Garudhar") + "_Female");
                int g0 = Segment(new Rect(p.x + 22, y + 26, p.width - 44, 34), new[] { "Male", femaleOk ? "Female" : "Female (soon)" }, app[Appearance.Gender]);
                if (g0 != app[Appearance.Gender] && (g0 == 0 || femaleOk)) { app[Appearance.Gender] = (byte)g0; changed = true; }
                Text(new Rect(p.x + 22, y + 84, 300, 22), "Height", 15, GoldText, TextAnchor.UpperLeft, true);
                int h = Segment(new Rect(p.x + 22, y + 110, p.width - 44, 34), Appearance.HeightNames, Mathf.Max(app[Appearance.Height] - 1, 0));
                if (h + 1 != app[Appearance.Height]) { app[Appearance.Height] = (byte)(h + 1); changed = true; }
                Text(new Rect(p.x + 22, y + 168, 300, 22), "Build", 15, GoldText, TextAnchor.UpperLeft, true);
                int b = Segment(new Rect(p.x + 22, y + 194, p.width - 44, 34), Appearance.BuildNames, Mathf.Max(app[Appearance.Build] - 1, 0));
                if (b + 1 != app[Appearance.Build]) { app[Appearance.Build] = (byte)(b + 1); changed = true; }
                Text(new Rect(p.x + 22, y + 260, p.width - 44, 60), "Drag on the left to turn your character.", 13, Dim, TextAnchor.UpperLeft, false, true);
            }
            else if (s.Step == 2)
            {
                Text(new Rect(p.x + 22, y, p.width - 44, 22), "Hairstyle  -  " + Appearance.HairStyleChoices[Mathf.Clamp(app[Appearance.HairStyle], 0, 6)], 15, GoldText, TextAnchor.UpperLeft, true);
                int hs = Segment(new Rect(p.x + 22, y + 26, p.width - 44, 30), Appearance.HairStyleChoices, app[Appearance.HairStyle]);
                if (hs != app[Appearance.HairStyle]) { app[Appearance.HairStyle] = (byte)hs; changed = true; }
                var skinCols = new Color[7]; for (int i = 0; i < 7; i++) skinCols[i] = Color.Lerp(new Color(0.98f, 0.84f, 0.74f), new Color(0.32f, 0.20f, 0.14f), i / 6f);
                Text(new Rect(p.x + 22, y + 66, p.width - 44, 22), "Skin tone  -  " + Appearance.SkinNames[Mathf.Clamp(app[Appearance.Skin] - 1, 0, 6)], 15, GoldText, TextAnchor.UpperLeft, true);
                int sk = Swatches(p.x + 22, y + 92, skinCols, app[Appearance.Skin], 7, 44f, 8f);
                if (sk != app[Appearance.Skin]) { app[Appearance.Skin] = (byte)sk; changed = true; }
                Text(new Rect(p.x + 22, y + 148, p.width - 44, 22), "Hair colour  -  " + Appearance.HairNames[Mathf.Clamp(app[Appearance.Hair] - 1, 0, 11)], 15, GoldText, TextAnchor.UpperLeft, true);
                int hc = Swatches(p.x + 22, y + 174, Appearance.HairColors, app[Appearance.Hair], 6, 44f, 10f);
                if (hc != app[Appearance.Hair]) { app[Appearance.Hair] = (byte)hc; changed = true; }
                Text(new Rect(p.x + 22, y + 274, p.width - 44, 22), "Eye colour  -  " + Appearance.EyeNames[Mathf.Clamp(app[Appearance.Eyes] - 1, 0, 11)], 15, GoldText, TextAnchor.UpperLeft, true);
                int ec = Swatches(p.x + 22, y + 300, Appearance.EyeColors, app[Appearance.Eyes], 6, 44f, 10f);
                if (ec != app[Appearance.Eyes]) { app[Appearance.Eyes] = (byte)ec; changed = true; }
            }
            else
            {
                // The name other players read over your head. Stored on this device; the server trims and caps it.
                if (_field == null) _field = new GUIStyle(GUI.skin.textField) { fontSize = 16 };
                Text(new Rect(p.x + 22, y, 130, 24), "Name", 15, GoldText, TextAnchor.UpperLeft, true);
                string nm = GUI.TextField(new Rect(p.x + 150, y - 4, p.width - 172, 32), s.PlayerName, 16, _field);
                if (nm != s.PlayerName) { s.PlayerName = nm; PlayerPrefs.SetString("char_name", nm); }
                Text(new Rect(p.x + 150, y + 30, p.width - 172, 18), "Shown over your head to other players.", 12, Dim, TextAnchor.UpperLeft);
                string[] rows =
                {
                    "People", RaceName[race] + " - " + RaceTag[race],
                    "Job", GameBootstrap.BaseJobName(s.PickClass) + " (" + GameBootstrap.ClassName(s.PickClass) + " at Lv30)",
                    "Gender", app[Appearance.Gender] == 0 ? "Male" : "Female",
                    "Height", Appearance.HeightNames[Mathf.Clamp(app[Appearance.Height] - 1, 0, 4)],
                    "Build", Appearance.BuildNames[Mathf.Clamp(app[Appearance.Build] - 1, 0, 3)],
                    "Skin", Appearance.SkinNames[Mathf.Clamp(app[Appearance.Skin] - 1, 0, 6)],
                    "Hairstyle", Appearance.HairStyleChoices[Mathf.Clamp(app[Appearance.HairStyle], 0, 6)],
                    "Hair colour", Appearance.HairNames[Mathf.Clamp(app[Appearance.Hair] - 1, 0, 11)],
                    "Eyes", Appearance.EyeNames[Mathf.Clamp(app[Appearance.Eyes] - 1, 0, 11)],
                    "Land", RaceZone[race],
                };
                for (int i = 0; i < rows.Length; i += 2)
                {
                    float ry = y + 58 + i / 2 * 24;   // i counts entries, so each pair is one line
                    Text(new Rect(p.x + 22, ry, 130, 24), rows[i], 15, Dim, TextAnchor.UpperLeft, true);
                    Text(new Rect(p.x + 150, ry, p.width - 170, 24), rows[i + 1], 16, Color.white, TextAnchor.UpperLeft, true);
                }
                Text(new Rect(p.x + 22, y + 58 + rows.Length / 2 * 24 + 8, p.width - 44, 60), "You begin at level 1 in " + RaceZone[race] + ", in the first set of your people's gear.", 14, Dim, TextAnchor.UpperLeft, false, true);
            }
            if (changed) g.RefreshPreview();
            // navigation
            if (s.Step > 0) { if (BigButton(new Rect(p.x + 22, p.yMax - 64, 130, 46), "< Back", false)) g.CreatorStep(s.Step - 1); }
            else if (BigButton(new Rect(p.x + 22, p.yMax - 64, 130, 46), "< People", false)) g.GoRace();
            if (s.Step < 3) { if (BigButton(new Rect(p.xMax - 22 - 180, p.yMax - 64, 180, 46), "Next >")) g.CreatorStep(s.Step + 1); }
            else if (BigButton(new Rect(p.xMax - 22 - 220, p.yMax - 64, 220, 46), "CREATE")) g.CreateCharacter();
            // drag to turn the hero
            if (Event.current.type == EventType.MouseDrag && Mouse().x < p.x - 10) g.Stage?.Turn(Event.current.delta.x * 0.7f);
        }

        // ------------------------------------------------------------ story

        static void IntroScreen(GameBootstrap g)
        {
            var s = g.S; int race = s.Race;
            var pages = IntroText[race];
            Veil(360, 360, 0f, 0.93f);
            float t = Time.time - s.IntroStart;
            var text = pages[Mathf.Clamp(s.IntroPage, 0, pages.Length - 1)];
            int shown = Mathf.Clamp((int)(t * 45f), 0, text.Length);
            Text(new Rect(_w * 0.5f - 460, 470, 920, 150), text.Substring(0, shown), 23, Color.white, TextAnchor.UpperCenter, true, true);
            for (int i = 0; i < pages.Length; i++) Fill(new Rect(_w * 0.5f - pages.Length * 14 + i * 28, 640, 18, 5), i == s.IntroPage ? RaceCol[race] : new Color(1, 1, 1, 0.25f));
            bool last = s.IntroPage >= pages.Length - 1;
            if (BigButton(new Rect(_w - 250, 650, 200, 46), last ? "BEGIN" : "Continue >")) { if (shown < text.Length) s.IntroStart = Time.time - 99f; else g.IntroNext(); }
            if (BigButton(new Rect(_w - 250, 24, 200, 38), "Skip story", false)) g.EnterNew();
        }
    }
}
