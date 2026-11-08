using System;
using System.Collections.Generic;
using System.IO;
using System.Collections;
using Lemurian.Net;
using UnityEngine.Networking;
using UnityEngine;

namespace Lemurian
{
    /// The whole client: network pump, input, entity views, camera, effects. Server decides everything;
    /// this class only sends intent and draws what the server says.
    public sealed class GameBootstrap : MonoBehaviour
    {
        public const uint NpcBase = 3000000, NodeBase = 4000000, MobBase = 1000000;

        public GameState S = new GameState();
        public readonly Dictionary<uint, Entity> Ents = new Dictionary<uint, Entity>();
        public readonly List<SkillInfo> Hotbar = new List<SkillInfo>();
        /// The player's twelve hotbar slots, by skill id (0 empty). Rebuilt from the server's skill list and the
        /// locally saved arrangement; the server never sees the layout.
        public readonly ushort[] Bar = new ushort[HotbarLayout.Slots];
        const string BarPref = "lemurian.hotbar";
        public Camera Cam;

        NetClient _net;
        Sfx _sfx;
        Music _music;
        Vfx _vfx;
        System.Diagnostics.Process _server;
        bool _serverTried;
        float _startT, _lastHello, _nextInput, _lastSend, _nextLandmark;
        float _yaw = 20f, _pitch = 24f, _dist = 10f;
        Vector2 _lastMouse; bool _hadMouse; bool _sentCombat = true, _sentRun, _devShopDone, _devTradeDone;
        /// Development only: `LEMURIAN_PARTYINVITE=<name>` invites that player once after joining, and
        /// `LEMURIAN_PARTYAUTO=1` answers every party invitation with Accept.
        string _partyInviteName; bool _partyAutoAccept;

        /// Camera presets relative to the way the character faces: 0 back (default), 1 front, 2 left side, 3 right side, 4 top-down, 5 reset.
        public void SetView(int v)
        {
            var me = MeEnt; float f = me != null && me.T != null ? me.T.eulerAngles.y : _yaw;
            switch (v)
            {
                case 0: _yaw = f; _pitch = 20f; break;
                case 1: _yaw = f + 180f; _pitch = 14f; break;
                case 2: _yaw = f + 90f; _pitch = 12f; break;
                case 3: _yaw = f - 90f; _pitch = 12f; break;
                case 4: _pitch = 85f; break;
                default: _yaw = f; _pitch = 24f; _dist = 10f; break;
            }
        }
        Vector2 _lastDir = new Vector2(9f, 9f);
        GameObject _targetRing;
        bool _seenSelf;
        string _host = "127.0.0.1";
        bool _auto;
        float _autoTalk;
        string _shotPath; float _shotAt; bool _shotDone;
        string _focusName; float _focusY = 1.7f; bool _focusLogged;   // dev: LEMURIAN_FOCUSY=<m> looks at another height of the player (close-ups)
        Vector3? _camAt; // dev: LEMURIAN_CAM="yaw,pitch,dist,x,z" parks the camera on a world point instead of the player
        float _shake;    // camera jolt in metres, set by a blow and decaying in UpdateCamera
        float _hitStop;  // unscaled seconds left of a boss-phase hit-stop
        GameObject _castFx; float _castFxBorn, _castFxEnd;
        float _nextStep;
        readonly Dictionary<uint, float> _mobStep = new Dictionary<uint, float>();   // per-mob scuff clock
        /// Snapshots are encoded on the tick thread but sent from a pool of sender threads, so one can overtake
        /// another. The tick stamps every snapshot; anything not newer than the last applied one is stale.
        ulong _lastSnapTick;

        public Entity MeEnt { get { Entity e; return S.MyId != 0 && Ents.TryGetValue(S.MyId, out e) ? e : null; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindFirstObjectByType<GameBootstrap>() != null) return;
            new GameObject("Lemurian").AddComponent<GameBootstrap>();
        }

        // ------------------------------------------------------------------ lifecycle

        void Start()
        {
            // Play at the biggest size the screen allows (a maximised window), unless a size was asked for on the command line (tests, screenshots).
            bool sized = false;
            foreach (var arg in Environment.GetCommandLineArgs()) if (arg == "-screen-width" || arg == "-screen-height") sized = true;
            if (!sized && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LEMURIAN_SHOT")))
            {
                var d = Display.main;
                Screen.SetResolution(d.systemWidth, d.systemHeight, FullScreenMode.MaximizedWindow);
            }
            Application.targetFrameRate = 60;
            Application.runInBackground = true;
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional) l.enabled = false; // the default scene sun; WorldBuilder adds ours
            SetupCamera();
            _sfx = Sfx.Create();
            _music = Music.Create();
            _vfx = Vfx.Create();
            _host = Environment.GetEnvironmentVariable("LEMURIAN_HOST") ?? "127.0.0.1";
            _auto = Environment.GetEnvironmentVariable("LEMURIAN_AUTOPLAY") == "1"; // verification only: plays quest 1 itself
            _net = new NetClient(_host, 7777) { Token = LoadToken() };
            var envApp = Environment.GetEnvironmentVariable("LEMURIAN_APP");   // dev: "gender,skin,hair,eyes,height,build"
            if (!string.IsNullOrEmpty(envApp)) { var parts = envApp.Split(','); for (int i = 0; i < 7 && i < parts.Length; i++) { byte v; if (byte.TryParse(parts[i], out v)) _net.App[i] = v; } }
            LoadAuto();
            S.AccountEmail = PlayerPrefs.GetString("account_email", "");
            S.PlayerName = PlayerPrefs.GetString("char_name", "Pelaut");
            var envName = Environment.GetEnvironmentVariable("LEMURIAN_NAME");   // dev: verify nameplates with two clients on one machine
            if (!string.IsNullOrEmpty(envName)) S.PlayerName = envName;
            if (string.IsNullOrEmpty(PlayerPrefs.GetString("account_token", ""))) S.AccountEmail = "";
            _startT = Time.time;
            int envClass;
            if (int.TryParse(Environment.GetEnvironmentVariable("LEMURIAN_CLASS"), out envClass) && envClass >= 1 && envClass <= 6) S.ChosenClass = (ushort)envClass;
            S.LastPacket = Time.time;
            if (S.ChosenClass != 0) S.Scr = GameState.Screen.Play;
            else { S.Scr = GameState.Screen.Title; EnsureStage(); ShowPeople(); DevScreen(); }
            // Development/verification switches: LEMURIAN_HELP=0 hides the help panel, LEMURIAN_CAM="yaw,pitch,dist".
            if (Environment.GetEnvironmentVariable("LEMURIAN_HELP") == "0") S.ShowHelp = false;
            _focusName = Environment.GetEnvironmentVariable("LEMURIAN_FOCUS");
            if (float.TryParse(Environment.GetEnvironmentVariable("LEMURIAN_FOCUSY"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var fy)) _focusY = fy; // dev: lock the camera on the NPC or mob with this name
            var shot = Environment.GetEnvironmentVariable("LEMURIAN_SHOT"); // dev: "path.png,seconds" renders the 3D view to a file and quits
            if (!string.IsNullOrEmpty(shot)) { var sp = shot.Split(','); _shotPath = sp[0]; float.TryParse(sp.Length > 1 ? sp[1] : "14", out _shotAt); }
            var open = Environment.GetEnvironmentVariable("LEMURIAN_OPEN") ?? ""; // dev: "inv,eq,quest" opens panels at start
            S.Combat = System.Environment.GetEnvironmentVariable("LEMURIAN_STANCE") != "relaxed";
            S.ShowOptions = open.Contains("options"); if (Environment.GetEnvironmentVariable("LEMURIAN_FXTEST") != null) Invoke(nameof(DevFx), 5.5f);
            if (Environment.GetEnvironmentVariable("LEMURIAN_VFXTEST") != null || Environment.GetEnvironmentVariable("LEMURIAN_IMPACTTEST") != null || Environment.GetEnvironmentVariable("LEMURIAN_FLASHTEST") != null) Invoke(nameof(DevVfx), 5.3f);
            if (Environment.GetEnvironmentVariable("LEMURIAN_PARTYTEST") != null) Invoke(nameof(DevParty), 4f);
            // Two clients on one machine: A names B to invite, B answers so the roster can be checked end to end.
            _partyInviteName = Environment.GetEnvironmentVariable("LEMURIAN_PARTYINVITE");
            _partyAutoAccept = Environment.GetEnvironmentVariable("LEMURIAN_PARTYAUTO") == "1";
            if (!string.IsNullOrEmpty(_partyInviteName)) InvokeRepeating(nameof(DevPartyInvite), 4f, 1f);
            S.ShowInventory = open.Contains("inv"); S.BagOpen[0] = S.ShowInventory; S.ShowEquipment = open.Contains("eq"); S.ShowQuests = open.Contains("quest"); S.ShowAuto = open.Contains("auto"); S.ShowSkills = open.Contains("skills"); S.ShowMap = open.Contains("map");
            var cam = Environment.GetEnvironmentVariable("LEMURIAN_CAM");
            if (!string.IsNullOrEmpty(cam))
            {
                var parts = cam.Split(',');
                float v;
                if (parts.Length >= 3 && float.TryParse(parts[0], out v)) { _yaw = v; float.TryParse(parts[1], out _pitch); float.TryParse(parts[2], out _dist); }
                if (parts.Length == 5 && float.TryParse(parts[3], out var cx) && float.TryParse(parts[4], out var cz)) _camAt = new Vector3(cx, 0f, cz);
            }
        }

        void SetupCamera()
        {
            Cam = Camera.main;
            if (Cam == null)
            {
                var go = new GameObject("MainCamera");
                go.tag = "MainCamera";
                Cam = go.AddComponent<Camera>();
                go.AddComponent<AudioListener>();
            }
            Cam.clearFlags = CameraClearFlags.SolidColor;
            Cam.backgroundColor = new Color(0.62f, 0.78f, 0.82f);
            Cam.fieldOfView = 52f;
            Cam.nearClipPlane = 0.3f;
            Cam.farClipPlane = 700f;
            Cam.transform.position = new Vector3(0, 12, -14);
            Cam.transform.rotation = Quaternion.Euler(30, 0, 0);
        }

        void OnApplicationQuit()
        {
            try { if (_server != null && !_server.HasExited) _server.Kill(); } catch (Exception) { }
            if (_net != null) _net.Close();
        }

        void OnGUI() { Hud.Draw(this); }

        /// Dev capture that works with the display asleep: render the main camera into a texture and write a PNG.
        /// Dev capture that includes the OnGUI interface (the render-texture capture below leaves it out): LEMURIAN_SHOTHUD=1.
        IEnumerator TakeShotHud()
        {
            _shotDone = true;
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(_shotPath, tex.EncodeToPNG());
            Debug.Log("SHOT (hud) written " + _shotPath);
            Application.Quit();
        }

        void TakeShot()
        {
            _shotDone = true;
            try
            {
                var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
                var prev = Cam.targetTexture;
                Cam.targetTexture = rt;
                Cam.Render();
                Cam.targetTexture = prev;
                RenderTexture.active = rt;
                var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                tex.Apply();
                RenderTexture.active = null;
                File.WriteAllBytes(_shotPath, tex.EncodeToPNG());
                Debug.Log("SHOT written " + _shotPath);
            }
            catch (Exception e) { Debug.LogWarning("SHOT failed: " + e.Message); }
            Application.Quit();
        }

        void Update()
        {
            // A boss phase transition dips the clock for a moment; recover on the unscaled clock so it always ends.
            if (_hitStop > 0f)
            {
                _hitStop -= Time.unscaledDeltaTime;
                if (_hitStop <= 0f) Time.timeScale = 1f;
            }
            PumpNet();
            if (!S.Joined) Connecting();
            else HandleInput();
            UpdateEntities(Time.deltaTime);
            UpdateCamera(Time.deltaTime);
            UpdateWorldFeel();
            TickBossCast();
            AutoPotions();
            var meE = MeEnt; if (meE != null && meE.Anim != null) meE.Anim.SetCombat(S.Combat);
            Gaze.Player = meE != null ? meE.T : null;   // NPCs turn their heads toward the body they are watching
            if (S.Joined && !_devShopDone && Time.time - _startT > 7f)
            {
                _devShopDone = true;   // dev: LEMURIAN_OPENSHOP=<npc id> opens that trader's window (screenshots)
                int sid; if (int.TryParse(Environment.GetEnvironmentVariable("LEMURIAN_OPENSHOP"), out sid)) _net.SendInteract(3000000u + (uint)sid);
            }
            if (S.Joined && !_devTradeDone && Time.time - _startT > 6f)
            {
                _devTradeDone = true;
                // dev: LEMURIAN_TRADE=<name> lays a trade table out from the first bag pieces (screenshots)
                string tn = Environment.GetEnvironmentVariable("LEMURIAN_TRADE");
                if (!string.IsNullOrEmpty(tn)) DevTradeTable(tn);
            }
            // dev: LEMURIAN_CHAT=<text> says it once after joining, so a HUD screenshot can show the zone chat.
            string devChat = Environment.GetEnvironmentVariable("LEMURIAN_CHAT");
            if (!string.IsNullOrEmpty(devChat) && S.Joined && Time.time - _startT > 5f) { Environment.SetEnvironmentVariable("LEMURIAN_CHAT", null); _net.SendChat(devChat); }
            // dev: LEMURIAN_ASK=<question> asks the nearest NPC once, to exercise the whole speech seam headlessly.
            string devAsk = Environment.GetEnvironmentVariable("LEMURIAN_ASK");
            if (!string.IsNullOrEmpty(devAsk) && S.Joined && Time.time - _startT > 5f)
            {
                uint askNpc = NearestNpc(5f);
                if (askNpc != 0)
                {
                    Environment.SetEnvironmentVariable("LEMURIAN_ASK", null);
                    Debug.Log("ASK " + askNpc + " from " + MeEnt.T.position.ToString("0.0"));
                    _net.SendAsk(askNpc, devAsk);
                }
            }
            if (S.Joined && S.Combat != _sentCombat) { _sentCombat = S.Combat; _net.SendStance(!S.Combat); }
            // UDP has no close: when nothing has arrived for a few seconds, say hello again from the same socket. The
            // server resumes the live body (token match) or joins the saved character, so a blip costs only the gap.
            if (S.Joined && Time.time - S.LastPacket > 3f && Time.time - _lastHello > 2f) { _net.SendHello(S.PlayerName, S.ChosenClass); _lastHello = Time.time; }
            // The menu screens are OnGUI only, so a HUD capture is also allowed before joining (dev screenshots).
            bool hudShot = Environment.GetEnvironmentVariable("LEMURIAN_SHOTHUD") == "1";
            if (!string.IsNullOrEmpty(_shotPath) && !_shotDone && (S.Joined || _devScreen != null || hudShot) && Time.time - _startT > _shotAt) { if (hudShot) StartCoroutine(TakeShotHud()); else TakeShot(); }
        }

        // ------------------------------------------------------------------ connecting

        void Connecting()
        {
            float t = Time.time - _startT;
            if (S.ChosenClass != 0 && Time.time - _lastHello > 0.6f) { _net.SendHello(S.PlayerName, S.ChosenClass); _lastHello = Time.time; }
            bool local = _host == "127.0.0.1" || _host == "localhost";
            if (local && !_serverTried && t > 1.5f) TryStartServer();
            if (S.ChosenClass == 0) S.Status = "Choose your path";
            else if (t > 14f) S.Status = "Cannot reach the server at " + _host + ":7777.  Build it with:  cd server && cargo build --release";
            else if (_serverTried && _server != null) S.Status = "Starting the local server...";
            else S.Status = "Connecting to " + _host + "...";
        }

        void TryStartServer()
        {
            _serverTried = true;
            string bin = Environment.GetEnvironmentVariable("LEMURIAN_SERVER_BIN");
            if (string.IsNullOrEmpty(bin) || !File.Exists(bin))
            {
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string[] candidates =
                {
                    Path.Combine(Application.dataPath, "..", "..", "server", "target", "release", "gameserver"),             // Unity Editor
                    Path.Combine(Application.dataPath, "..", "..", "..", "..", "gameserver"),                               // build/Lemurian.app next to build/gameserver
                    Path.Combine(Application.dataPath, "..", "..", "..", "..", "..", "server", "target", "release", "gameserver"), // build/Lemurian.app inside the repo
                    Path.Combine(home, "dev", "Lemurian", "server", "target", "release", "gameserver"),
                };
                bin = null;
                foreach (var c in candidates)
                {
                    string full = Path.GetFullPath(c);
                    if (File.Exists(full)) { bin = full; break; }
                }
            }
            if (bin == null) { S.Status = "Server binary not found. Build it:  cd server && cargo build --release"; return; }
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo(bin) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(bin) };
                // Persistence: use DATABASE_URL when set, else the local development Postgres from server/docker-compose.yml (the server runs without it if unreachable).
                if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DATABASE_URL")))
                    psi.Environment["DATABASE_URL"] = "postgres://lemurian:lemurian_dev@127.0.0.1:5433/lemurian";
                _server = System.Diagnostics.Process.Start(psi);
            }
            catch (Exception e) { S.Status = "Could not start the server: " + e.Message; }
        }

        // ------------------------------------------------------------------ network messages

        /// A random 64-bit id stored on this device: it names the saved character. Verification runs (screenshots, autoplay) use none.
        static ulong LoadToken()
        {
            ulong env;
            if (ulong.TryParse(Environment.GetEnvironmentVariable("LEMURIAN_TOKEN"), out env)) return env;
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LEMURIAN_SHOT")) || Environment.GetEnvironmentVariable("LEMURIAN_AUTOPLAY") == "1") return 0;
            ulong t;
            if (ulong.TryParse(PlayerPrefs.GetString("account_token", ""), out t) && t != 0) return t;   // signed-in account
            if (ulong.TryParse(PlayerPrefs.GetString("lemurian_token", ""), out t) && t != 0) return t;   // guest on this device
            t = BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(), 0) | 1UL;
            PlayerPrefs.SetString("lemurian_token", t.ToString()); PlayerPrefs.Save();
            return t;
        }

        void PumpNet()
        {
            ServerMsg m;
            int guard = 0;
            while (guard++ < 200 && _net.Inbox.TryDequeue(out m))
            {
                S.LastPacket = Time.time;
                Handle(m);
            }
        }

        void Handle(ServerMsg m)
        {
            if (m is Welcome w)
            {
                _lastSnapTick = 0; // zone ticks restart when the router moves the character
                S.MyId = w.Id;
                AdoptOwnName(); // names may have arrived before the welcome packet
                if (!S.Joined) { S.Joined = true; S.SetToast("Kemuning Reach", new Color(0.97f, 0.82f, 0.42f)); }
            }
            else if (m is Snapshot sn) ApplyFull(sn.Tick, sn.Players, sn.Mobs);
            else if (m is SnapshotDelta sd) ApplyDelta(sd);
            else if (m is Hit h) OnHit(h);
            else if (m is PlayerNames pn) ApplyNames(pn);
            else if (m is Chat ch) S.AddLog(ch.Name + ": " + ch.Text, 5);
            else if (m is QuestLog q) OnQuestLog(q);
            else if (m is SelfState ss) OnSelfState(ss);
            else if (m is Dialogue d) { S.Dialogue = d; _autoTalk = Time.time; _sfx.Play("talk"); SpeakNpc(d.Npc, string.Join(" ", d.Lines), 0f, null); }
            else if (m is Speech sp) { S.AddLog(sp.Speaker + ": " + sp.Text, 5); Debug.Log("SPEECH " + sp.Speaker + ": " + sp.Text + " (" + sp.Secs.ToString("0.0") + "s)"); SpeakNpc(sp.Npc, sp.Text, sp.Secs, sp.Voice); }
            else if (m is Notice n) OnNotice(n);
            else if (m is Zone z)
            {
                if (S.Joined && S.ZoneName != z.Name && !string.IsNullOrEmpty(S.ZoneName)) { S.SetToast(z.Name, new Color(0.97f, 0.82f, 0.42f)); _sfx.Play("open", 0.8f); }
                S.ZoneName = z.Name; S.Landmarks = z.Landmarks;
                S.HasArena = z.HasArena; S.Arena = z.Arena;
                S.MobKinds.Clear();
                foreach (var k in z.Mobs) S.MobKinds[k.Kind] = k;
                BuildWorldOnce(z.Name, z.Landmarks);
            }
            else if (m is Npcs np) OnNpcs(np);
            else if (m is Skills sk)
            {
                S.Skills = sk.List;
                Hotbar.Clear();
                Hotbar.AddRange(sk.List);
                RebuildBar();
            }
            else if (m is Inventory inv)
            {
                if (inv.Chunk == 0) S.ItemsBuilding = new List<ItemInfo>();
                S.ItemsBuilding.AddRange(inv.Items);
                if (inv.Last)
                {
                    // A removal or pickup shifts bag slots: follow the piece by uid, not by position or definition id,
                    // so the strip stays on the exact copy it started on.
                    uint picked = S.AttunePlace == 1 && S.AttuneIndex >= 0 && S.AttuneIndex < S.Items.Count
                        ? S.Items[S.AttuneIndex].Uid : 0;
                    S.Items = S.ItemsBuilding;
                    if (S.AttunePlace == 1)
                    {
                        int at = picked == 0 ? -1 : S.Items.FindIndex(x => x.Uid == picked);
                        if (at >= 0) S.AttuneIndex = at;
                        else { S.AttunePlace = -1; S.AttuneIndex = -1; }
                    }
                }
            }
            else if (m is Equipment eq) S.Equipped = eq.Slots;
            else if (m is SetBonus sb) { S.SetFamily = sb.Family; S.SetPieces = sb.Pieces; S.SetHpPct = sb.HpPct; S.SetDmgPct = sb.DmgPct; S.SetDefPct = sb.DefPct; }
            else if (m is Mastery ms) S.Mastery = ms.Points;
            else if (m is Bags bg) S.Bags = Mathf.Clamp(bg.Owned, 1, 5);
            else if (m is Wallet wl) S.Kepeng = wl.Kepeng;
            else if (m is Job jb) { S.JobInfo = jb; S.JobOpen = true; }
            else if (m is Shop sh)
            {
                if (sh.Chunk == 0) { S.Shop.Clear(); S.ShopNpc = sh.Npc; S.PandeShop = false; S.AttunePlace = -1; S.AttuneIndex = -1; }
                S.Shop.AddRange(sh.Entries);
                if (sh.Last) { S.ShopOpen = true; S.PandeShop = sh.Pande; }
            }
            else if (m is Grades gr)
            {
                S.EquipGrades = gr.Equip; S.BagGrades = gr.Bag;
                // the sheen on your own body follows the best worn grade
                if (Ents.TryGetValue(S.MyId, out var mine)) ApplySheen(mine, BestGrade(gr.Equip, gr.Bag));
            }
            else if (m is AttuneRules ar)
            {
                // The rules are cached for the session: they also arrive on join so tooltips work away from the counter.
                S.Rules = ar;
                if (S.AttunePlace < 0)
                {
                    S.AttunePlace = 0; S.AttuneIndex = S.FirstWornGear();
                    if (S.AttuneIndex < 0) { S.AttunePlace = 1; S.AttuneIndex = -1; }
                }
            }
            else if (m is AttuneResult atr)
            {
                // Notice carries the words; here the strip and the character's sheen pulse. Grades follows with the numbers.
                bool held = atr.Result == 1;
                // A refusal carries its reason in Text alone (a success or snap also sends a Notice), so log it here.
                if (atr.Result == 4 && !string.IsNullOrEmpty(atr.Text)) S.AddLog(atr.Text, 4);
                if (held) S.AttuneFx = Time.time;
                else if (atr.Result == 2 || atr.Result == 3) S.AttuneFailFx = Time.time;
                if ((held || atr.Result == 2 || atr.Result == 3) && Ents.TryGetValue(S.MyId, out var me))
                {
                    var sheen = me.Go.GetComponent<GradeSheen>();
                    if (sheen == null) sheen = me.Go.AddComponent<GradeSheen>();
                    sheen.Pulse(held, held ? atr.Grade : BestGrade(S.EquipGrades, null));
                }
            }
            else if (m is PlayerGrades pg)
            {
                S.PlayerGrades[pg.Id] = pg.Grades;
                if (Ents.TryGetValue(pg.Id, out var other)) ApplySheen(other, BestGrade(pg.Grades, null));
            }
            else if (m is SpiritAura aura)
            {
                // The server sends this when a companion appears, changes rank or goes away, and again in the
                // keyframe for anyone who walked into view. Vessel 0 clears it.
                if (aura.Vessel == 0 || aura.Rank == 0) S.SpiritAuras.Remove(aura.Id);
                else S.SpiritAuras[aura.Id] = aura;
                if (Ents.TryGetValue(aura.Id, out var who)) ApplyAura(who);
            }
            else if (m is SpiritState st)
            {
                bool wasBound = S.Spirit != null && S.Spirit.Bound;
                S.Spirit = st;
                // The first binding opens the sheet so the new slot is not a secret.
                if (st.Bound && !wasBound) S.SpiritOpen = true;
            }
            else if (m is SpiritRules sr) S.SpiritRules = sr;
            else if (m is SpiritResult sr2)
            {
                // The server also sends a Notice with the words; here only the pulse on the sheet.
                if (sr2.Result == 1) S.SpiritFx = Time.time;
            }
            else if (m is TradeInvite ti)
            {
                // One ask at a time: a newer invitation replaces one still on the table.
                S.InviteFrom = ti.From; S.InviteName = ti.Name; S.InviteT = Time.time;
                S.AddLog(ti.Name + " asks to trade.", 1);
                _sfx.Play("talk", 0.8f);
            }
            else if (m is TradeState ts)
            {
                bool first = !S.Trading || S.TradeWith != ts.With;
                S.Trading = true; S.TradeWith = ts.With; S.TradeWithName = ts.WithName;
                S.TradeMine = ts.Mine; S.TradeTheirs = ts.Theirs;
                S.TradeMineKepeng = ts.MineKepeng; S.TradeTheirsKepeng = ts.TheirsKepeng;
                S.TradeMineOk = ts.MineOk; S.TradeTheirsOk = ts.TheirsOk;
                if (S.InviteFrom == ts.With) { S.InviteFrom = 0; S.InviteName = ""; }
                // Opening the window also opens bag 1, so there is something to offer from.
                if (first) { S.BagOpen[0] = true; S.ShowInventory = true; }
                // The field mirrors the server's number except while someone is typing into it.
                if (!S.TradeTyping) S.TradeKepengText = ts.MineKepeng == 0 ? "" : ts.MineKepeng.ToString();
            }
            else if (m is TradeClosed tc)
            {
                S.Trading = false; S.TradeWith = 0; S.TradeWithName = "";
                S.TradeMine.Clear(); S.TradeTheirs.Clear();
                S.TradeMineKepeng = S.TradeTheirsKepeng = 0;
                S.TradeMineOk = S.TradeTheirsOk = false;
                S.TradeKepengText = ""; S.TradeTyping = false;
                if (!string.IsNullOrEmpty(tc.Text)) S.AddLog(tc.Text, (byte)(tc.Result == 1 ? 3 : 4));
                else S.AddLog(tc.Result == 1 ? "The trade is done." : "The trade is closed.", (byte)(tc.Result == 1 ? 3 : 4));
                if (tc.Result == 1) { S.SetToast("Trade complete", new Color(0.6f, 1f, 0.7f)); _sfx.Play("open"); }
            }
            else if (m is PartyInvite pi)
            {
                // One ask at a time: a newer invitation replaces one still on the table.
                S.PartyInviteFrom = pi.From; S.PartyInviteName = pi.Name; S.PartyInviteT = Time.time;
                S.AddLog(pi.Name + " invites you to a party.", 1);
                _sfx.Play("talk", 0.8f);
                if (_partyAutoAccept) AcceptParty();
            }
            else if (m is PartyState ps)
            {
                bool had = S.Party.Count > 0;
                S.PartyLeader = ps.Leader;
                S.Party = ps.Members;
                // A roster means the invitation was taken (or is moot); an empty one means the party is over.
                if (ps.Members.Count > 0 && S.PartyInviteFrom != 0) { S.PartyInviteFrom = 0; S.PartyInviteName = ""; }
                if (had && ps.Members.Count == 0) S.AddLog("The party is done.", 4);
            }
            else if (m is Channel c)
            {
                if (c.Secs > 0) { S.ChannelStart = Time.time; S.ChannelEnd = Time.time + c.Secs; }
                else S.ChannelEnd = 0f;
            }
            else if (m is Died dd) { S.DeadUntil = Time.time + dd.RespawnSecs; S.Dialogue = null; _sfx.Play("die"); }
            else if (m is MobCast mc) OnMobCast(mc);
        }

        /// A boss cast is telegraphed before it lands: a growing ground ring at the strike point and the bar the HUD
        /// draws. The server resolves the damage itself; this only makes the warning readable.
        void OnMobCast(MobCast mc)
        {
            if (S.Cast != null && S.Cast.Seq == mc.Seq && S.Cast.Mob == mc.Mob) return;
            S.Cast = mc;
            S.CastStart = Time.time;
            S.CastEnd = Time.time + mc.Ms / 1000f;
            if (_castFx != null) Destroy(_castFx);
            var go = new GameObject("BossCast");
            float r = Mathf.Max(0.5f, mc.Radius);
            Art.Cyl(go.transform, new Vector3(0f, 0.06f, 0f), new Vector3(r * 2f, 0.01f, r * 2f), Art.Ghost(new Color(1f, 0.3f, 0.1f, 0.20f)));
            Art.Cyl(go.transform, new Vector3(0f, 0.09f, 0f), new Vector3(r * 2f, 0.014f, r * 2f), Art.Ghost(new Color(1f, 0.72f, 0.2f, 0.55f)));
            go.transform.position = new Vector3(mc.X / 100f, 0f, mc.Y / 100f);
            go.transform.localScale = Vector3.one * 0.35f;
            _castFx = go;
            _castFxBorn = Time.time;
            _castFxEnd = S.CastEnd;
        }

        /// A phase change is the one boss moment that must not be missed: banner, jolt and a short hit-stop.
        void OnBossPhase(Entity e, byte to)
        {
            string name = MobName(e.Kind);
            S.Banner = name;
            S.BannerSub = to >= 2 ? "Enraged" : "The pit answers";
            S.BannerT = Time.time;
            S.SetToast(S.BannerSub, to >= 2 ? new Color(1f, 0.35f, 0.4f) : new Color(1f, 0.7f, 0.35f));
            ShakeCam(0.13f);
            _hitStop = Mathf.Max(_hitStop, 0.07f);
            Time.timeScale = 0.12f;
            _sfx.Play("open", 0.9f);
        }

        bool _worldBuilt; string _builtZone; readonly List<GameObject> _worldObjs = new List<GameObject>();
        Transform _zoneRoot, _nodeRoot;

        /// Builds the scene of a zone; when the server moves the character to another zone (a portal) the old scene is torn down first.
        void BuildWorldOnce(string zoneName, List<LandmarkInfo> landmarks)
        {
            if (_worldBuilt && _builtZone == zoneName) return;
            if (_worldBuilt) TearDownWorld();
            _worldBuilt = true; _builtZone = zoneName;
            var before = new HashSet<GameObject>(UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects());
            bool outpost = zoneName.StartsWith("Pos ");
            bool ash = zoneName.StartsWith("Ash") || zoneName == "Pos Bara";
            TerrainBuilder.Build(ash, outpost);
            // dev: LEMURIAN_FOOT="x,z" logs the surface a step there lands on (footstep sound check without walking)
            var footProbe = Environment.GetEnvironmentVariable("LEMURIAN_FOOT");
            if (!string.IsNullOrEmpty(footProbe))
            {
                var fp = footProbe.Split(',');
                if (fp.Length == 2
                    && float.TryParse(fp[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var px)
                    && float.TryParse(fp[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var pz))
                    Debug.Log("[FOOT] " + Ground.FootAt(px, pz) + " at " + px + "," + pz);
            }
            // dev: LEMURIAN_POSVIEW=bara|gapura swaps an outpost set into the current zone, so its props can be judged in a still.
            var posView = Environment.GetEnvironmentVariable("LEMURIAN_POSVIEW");
            Transform root = posView != null ? PosBuilder.Build(posView == "bara")
                : outpost ? PosBuilder.Build(ash) : ash ? AshPeakBuilder.Build() : WorldBuilder.Build();
            _zoneRoot = root; _nodeRoot = null;
            // If the node list arrived before the zone build, draw it now; otherwise `OnNpcs` does.
            if (S.Nodes.Count > 0) VeinNode.BuildAll(_zoneRoot, S.Nodes, ref _nodeRoot);
            foreach (var lm in landmarks) if (lm.Name.StartsWith("Portal")) PortalGate.Build(root, lm.X, lm.Y, 2.4f, ash);
            BuildArena(root);
            if (Cam != null) Cam.backgroundColor = ash ? new Color(0.50f, 0.36f, 0.32f) : new Color(0.62f, 0.78f, 0.82f);
            PostFx.Sky(ash);
            PostFx.Apply(Cam, ash);
            _worldObjs.Clear();
            foreach (var g in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects()) if (!before.Contains(g)) _worldObjs.Add(g);
            // dev: LEMURIAN_FORGE="x,z[,height]" stands a code-built character there, so the forge can be judged in a still.
            var forge = Environment.GetEnvironmentVariable("LEMURIAN_FORGE");
            if (!string.IsNullOrEmpty(forge)) ForgeDemo(forge, root);
        }

        /// The pit's edge, so a fight reads as a place with a boundary instead of invisible rules.
        void BuildArena(Transform root)
        {
            if (!S.HasArena || S.Arena.Radius <= 0f) return;
            var go = new GameObject("PitArena");
            go.transform.SetParent(root, false);
            float gy = Ground.Y(S.Arena.X, S.Arena.Y);
            go.transform.position = new Vector3(S.Arena.X, gy, S.Arena.Y);
            var glow = Art.Mat(new Color(1f, 0.42f, 0.2f), 1.5f);
            Armor.Mk(go.transform, MeshKit.Torus(S.Arena.Radius, 0.10f, 128, 4), glow, new Vector3(0f, 0.12f, 0f), Vector3.zero, 1f);
            Armor.Mk(go.transform, MeshKit.Torus(S.Arena.Radius - 0.8f, 0.04f, 128, 3),
                Art.Ghost(new Color(1f, 0.5f, 0.2f, 0.35f)), new Vector3(0f, 0.10f, 0f), Vector3.zero, 1f);
        }

        /// The telegraphed cast grows toward the moment it lands; the server's Hit then tells us it resolved.
        void TickBossCast()
        {
            if (_castFx == null) return;
            float span = Mathf.Max(0.01f, _castFxEnd - _castFxBorn);
            float t = Mathf.Clamp01((Time.time - _castFxBorn) / span);
            _castFx.transform.localScale = Vector3.one * (0.35f + 0.65f * t);
            if (Time.time >= _castFxEnd + 0.25f) { Destroy(_castFx); _castFx = null; S.Cast = null; }
        }

        /// Places a code-built humanoid and poses it with inverse kinematics: feet planted on the ground with the
        /// knees flexed, one hand out in front. No imported model and no animation clip is involved.
        void ForgeDemo(string spec, Transform parent)
        {
            var p = spec.Split(',');
            float f0 = 0f, f1 = 0f, h = 1.78f;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (p.Length > 0) float.TryParse(p[0], System.Globalization.NumberStyles.Float, inv, out f0);
            if (p.Length > 1) float.TryParse(p[1], System.Globalization.NumberStyles.Float, inv, out f1);
            if (p.Length > 2) float.TryParse(p[2], System.Globalization.NumberStyles.Float, inv, out h);
            float x = f0, z = f1;
            var rig = CharacterForge.Build(HumanoidDef.Of(h), parent,
                Art.Mat(new Color(0.72f, 0.55f, 0.43f)), Art.Mat(new Color(0.31f, 0.38f, 0.46f)));
            float g = Ground.Y(x, z);
            rig.Root.position = new Vector3(x, g, z);
            Debug.Log("[FORGE] " + x + "," + z + " h=" + h + " bones=" + rig.Bones.Length);

            // Drop the hips a hand's width so the legs must fold, then drive the feet back onto the ground by IK.
            rig.Hips.position += Vector3.down * (0.06f * h);
            var kneePole = rig.Hips.position + Vector3.forward * (2f * h);
            Vector3 footL = new Vector3(x - 0.085f * h, g + 0.039f * h, z + 0.03f * h);
            Vector3 footR = new Vector3(x + 0.085f * h, g + 0.039f * h, z - 0.02f * h);
            CharacterForge.TwoBoneIk(rig.ThighL, rig.ShinL, rig.FootL, footL, kneePole);
            CharacterForge.TwoBoneIk(rig.ThighR, rig.ShinR, rig.FootR, footR, kneePole);

            // One arm hangs, the other reaches forward so both the shoulder and elbow read as bends rather than sticks.
            Vector3 handL = rig.ArmL.position + new Vector3(-0.06f * h, -0.30f * h, 0.03f * h);
            Vector3 handR = new Vector3(x + 0.20f * h, g + 0.72f * h, z + 0.30f * h);
            var elbowPole = rig.Chest.position + Vector3.back * h;
            CharacterForge.TwoBoneIk(rig.ArmL, rig.ForeL, rig.HandL, handL, elbowPole + Vector3.left * h);
            CharacterForge.TwoBoneIk(rig.ArmR, rig.ForeR, rig.HandR, handR, elbowPole + Vector3.right * h);
        }

        void TearDownWorld()
        {
            foreach (var g in _worldObjs) if (g != null) Destroy(g);
            _worldObjs.Clear();
            _zoneRoot = null; _nodeRoot = null;
            foreach (var kv in Ents) if (kv.Value.Go != null) Destroy(kv.Value.Go);
            Ents.Clear();
            S.Target = 0; S.Dialogue = null; CloseShop(); S.JobOpen = false;
            Ground.T = null;
        }

        void OnNotice(Notice n)
        {
            S.AddLog(n.Text, n.Kind);
            if (n.Text.StartsWith("Next:")) S.Hint = n.Text;
            if (n.Kind == 2) { _sfx.Play("echo", 0.9f); S.SetToast(n.Text.Length < 50 ? n.Text : "...", new Color(0.6f, 0.95f, 0.95f)); }
            else if (n.Kind == 1) _sfx.Play("loot");
            else if (n.Kind == 4) _sfx.Play("hurt", 0.4f);
        }

        void DevFx() { var m = MeEnt; if (m != null && m.T != null) FxScript.Play(Environment.GetEnvironmentVariable("LEMURIAN_FXTEST"), m.T.position + Vector3.up * 0.3f); Invoke(nameof(DevFx), 1.2f); }
        /// Dev switch `LEMURIAN_VFXTEST`: repeats a bolt, burst, ring and flash in front of the character so the
        /// effect set can be judged from a still.
        void DevVfx()
        {
            var m = MeEnt;
            if (m != null && m.T != null)
            {
                var at = m.T.position + m.T.forward * 3f + Vector3.up;
                var fire = new Color(1f, 0.55f, 0.2f);
                // 1 all, 2 burst, 3 ring, 4 zap, 5 flash — so one still can tell the primitives apart.
                var only = Environment.GetEnvironmentVariable("LEMURIAN_VFXTEST");
                bool all = only == "1";
                if (all || only == "2") _vfx.Burst(at, fire, 24, 5f);
                if (all || only == "3") _vfx.RingPulse(at, fire, 4f, 0.9f);
                if (all || only == "4") _vfx.Zap(m.T.position + Vector3.up * 1.5f, at, fire, 0.15f, 0.55f);
                if (all || only == "5") _vfx.FlashAt(at, fire, 3f, 0.6f, 9f);
                // LEMURIAN_FLASHTEST: hold the hit flash on the nearest body, since the real one lasts a sixth of a
                // second and no still camera can be relied on to catch it. "me" flashes the player instead, which
                // is the one body guaranteed to be in frame.
                var flashTest = Environment.GetEnvironmentVariable("LEMURIAN_FLASHTEST");
                if (flashTest != null)
                {
                    if (flashTest == "me") HitFlash.Fire(m.T.gameObject, 0.9f, 6f);
                    else
                    {
                        Entity near = null; float best = float.MaxValue;
                        foreach (var kv in Ents)
                        {
                            var en = kv.Value;
                            if (en.T == null || en.Id == S.MyId || en.IsFx) continue;
                            float dd = (en.T.position - m.T.position).sqrMagnitude;
                            if (dd < best) { best = dd; near = en; }
                        }
                        if (near != null) HitFlash.Fire(near.T.gameObject, 0.9f, 6f);
                    }
                }
                // LEMURIAN_IMPACTTEST: every weapon's mark on a body, laid out in a row so one still shows all seven.
                // A number picks one type instead, for a close look.
                var impact = Environment.GetEnvironmentVariable("LEMURIAN_IMPACTTEST");
                if (impact != null)
                {
                    int sole; bool one = int.TryParse(impact, out sole);
                    for (int wt = 0; wt < 7; wt++)
                    {
                        if (one && wt != sole) continue;
                        float x = one ? 0f : (wt - 3) * 1.15f;
                        WeaponFx.Impact(m.T.position + m.T.right * x + m.T.forward * 1.8f + Vector3.up * 0.9f, wt, m.Class < 4, wt == 4);
                    }
                }
            }
            Invoke(nameof(DevVfx), 0.5f);
        }

        /// Development only: seed a roster and an invitation so the party HUD can be caught in a still. No second
        /// client sits down with the bot, and the server never sends this character a roster, so nothing overwrites
        /// it; a real PartyState would.
        void DevParty()
        {
            if (!S.Joined) { Invoke(nameof(DevParty), 0.5f); return; }
            S.Party = new System.Collections.Generic.List<Net.PartyMember>
            {
                new Net.PartyMember { Id = S.MyId, Name = "You", Hp = (ushort)S.Me.Hp, MaxHp = (ushort)S.Me.MaxHp, Level = (byte)Mathf.Clamp(S.Me.Level, 0, 255), Class = (byte)S.ChosenClass },
                new Net.PartyMember { Id = 900001, Name = "Raka", Hp = 640, MaxHp = 810, Level = 12, Class = 1 },
                new Net.PartyMember { Id = 900002, Name = "Sinta", Hp = 210, MaxHp = 540, Level = 9, Class = 4 },
            };
            S.PartyLeader = S.MyId;
            S.PartyInviteFrom = 900003; S.PartyInviteName = "Wira"; S.PartyInviteT = Time.time;
        }

        /// Development only: send one party invitation to the named player, once that name is in the zone list.
        void DevPartyInvite()
        {
            if (!S.Joined || string.IsNullOrEmpty(_partyInviteName)) return;
            foreach (var kv in Ents)
            {
                var e = kv.Value;
                // Player bodies carry no name of their own; the zone list keeps them by id.
                if (e.Id == S.MyId || !S.Names.TryGetValue(e.Id, out var n) || !string.Equals(n, _partyInviteName, StringComparison.Ordinal)) continue;
                _net.SendPartyInvite(e.Id);
                S.AddLog("Dev: inviting " + n + ".", 2);
                CancelInvoke(nameof(DevPartyInvite));
                return;
            }
        }

        void OnSelfState(SelfState ss)
        {
            if (_seenSelf && ss.Level > S.Me.Level)
            {
                S.SetToast("LEVEL " + ss.Level + "!", new Color(0.5f, 1f, 0.55f));
                _sfx.Play("level"); { var lme = MeEnt; if (lme != null && lme.T != null) FxScript.Play("levelup", lme.T.position + Vector3.up * 0.2f); }
                var me = MeEnt;
                if (me != null && me.T != null) { _vfx.RingPulse(me.T.position, new Color(0.5f, 1f, 0.6f), 6f, 1.1f); _vfx.Burst(me.T.position + Vector3.up, new Color(0.7f, 1f, 0.7f), 16, 5f); }
            }
            _seenSelf = true;
            S.Me = ss;
        }

        void OnQuestLog(QuestLog q)
        {
            bool known = S.KnownQuest(q.Quest);
            S.UpsertQuest(q);
            if (q.Status == 2) { _sfx.Play("complete"); S.SetToast("Quest complete", new Color(1f, 0.85f, 0.4f)); }
            else if (q.Status == 1) _sfx.Play("loot");
            else if (!known) _sfx.Play("accept");
        }

        void OnNpcs(Npcs np)
        {
            S.Npcs = np.Npc; S.Nodes = np.Nodes;
            // `Npcs` is re-sent whenever a quest marker changes; the node list is fixed for the zone, so build once.
            if (_zoneRoot != null && _nodeRoot == null) VeinNode.BuildAll(_zoneRoot, np.Nodes, ref _nodeRoot);
            foreach (var n in np.Npc)
            {
                Entity e;
                if (!Ents.TryGetValue(n.Id, out e))
                {
                    var go = Actors.Npc(n.Name);
                    e = new Entity { Id = n.Id, Go = go, T = go.transform, Anim = go.GetComponent<ActorAnim>(), IsNpc = true, Name = n.Name };
                    if (go.GetComponent<Gaze>() == null) go.AddComponent<Gaze>();
                    Ents[n.Id] = e;
                    e.T.position = new Vector3(n.X, 0, n.Y);
                    e.Initialised = true;
                }
                e.Target = new Vector3(n.X, 0, n.Y);
                e.Track.Add(Time.time, e.Target);
                e.Marker = n.Marker;
            }
        }

        /// The local player's weapon type, read off the equipped weapon (slot 5). Falls back to a knife when bare.
        int MyWeaponType()
        {
            uint uid = S.Equipped.Length > 5 ? S.Equipped[5] : 0;
            if (uid == 0) return 0;
            foreach (var it in S.Items) if (it.Uid == uid) return it.WType;
            return 0;
        }

        void OnHit(Hit h)
        {
            Entity victim; Ents.TryGetValue(h.Target, out victim);
            // A blow I give or take brings the war layer up, and so does a fight within earshot; it lets go eight
            // seconds after the last one.
            if (_music != null)
            {
                bool mine = h.Attacker == S.MyId || h.Target == S.MyId;
                var meNow = MeEnt;
                bool near = !mine && victim != null && victim.T != null && meNow != null && meNow.T != null
                            && (victim.T.position - meNow.T.position).sqrMagnitude < 18f * 18f;
                if (mine || near) _music.Tense();
            }
            // Swing on the attacker and flinch on the victim, so a fight reads as blows instead of numbers alone.
            Entity striker; if (Ents.TryGetValue(h.Attacker, out striker) && striker.Anim != null) striker.Anim.Lunge();
            if (victim != null && victim.Anim != null && h.Target != S.MyId) victim.Anim.Flinch();
            // The struck body lights up for an instant, so the eye lands on the same target the number is over.
            if (victim != null && victim.T != null) HitFlash.Fire(victim.T.gameObject, h.Kill ? 1f : 0.8f);
            var me = MeEnt;
            if (h.Target == S.MyId)
            {
                S.HurtT = Time.time;
                _sfx.Play("hurt", 0.6f);
                ShakeCam(0.055f + Mathf.Min(0.05f, h.Damage * 0.0012f));   // the camera takes the hit before the health bar does
                if (me != null && me.T != null)
                {
                    S.Floats.Add(new FloatText { Pos = me.T.position + Vector3.up * 2.2f, Text = "-" + h.Damage, C = new Color(1f, 0.35f, 0.3f), Born = Time.time });
                    Entity attacker;
                    if (Ents.TryGetValue(h.Attacker, out attacker) && attacker.T != null && attacker.Kind != 1 && attacker.Kind != 3 && attacker.Kind != 5)
                        _vfx.Zap(attacker.T.position + Vector3.up * 1.3f, me.T.position + Vector3.up * 1.2f, attacker.Kind == 4 ? new Color(1f, 1f, 0.5f) : attacker.Kind == 8 ? new Color(1f, 0.3f, 0.6f) : new Color(1f, 0.55f, 0.25f), 0.07f, 0.12f);
                }
            }
            else if (h.Attacker == S.MyId && victim != null && victim.T != null)
            {
                S.Floats.Add(new FloatText { Pos = victim.T.position + Vector3.up * 2f, Text = h.Damage.ToString(), C = h.Kill ? new Color(1f, 0.85f, 0.3f) : Color.white, Born = Time.time, Size = h.Kill ? 1.3f : 1f });
                _sfx.Play("hit", 0.5f);
                ShakeCam(h.Kill ? 0.075f : 0.03f);   // a landing blow nudges the frame; a killing one thumps
                WeaponFx.Impact(victim.T.position + Vector3.up * 0.95f, MyWeaponType(), me != null && me.Class < 4, h.Kill);
                if (h.Kill) _sfx.Play("kill", 0.7f);
            }
        }

        /// Names arrive as a full list in chunks on joining, then as one-entry deltas (an empty name means that id left).
        void ApplyNames(PlayerNames pn)
        {
            if (pn.Full && pn.Chunk == 0) S.Names.Clear();
            foreach (var pair in pn.Names)
            {
                if (pair.Value.Length == 0) S.Names.Remove(pair.Key);
                else S.Names[pair.Key] = pair.Value;
            }
            AdoptOwnName();
        }

        /// The server owns the character's name once it is saved, so a second machine stops showing the local default.
        void AdoptOwnName()
        {
            string who;
            if (S.MyId == 0 || !S.Names.TryGetValue(S.MyId, out who) || string.IsNullOrEmpty(who) || who == S.PlayerName) return;
            S.PlayerName = who;
            PlayerPrefs.SetString("char_name", who);
            PlayerPrefs.Save();
        }

        // ------------------------------------------------------------------ snapshot -> entities

        static Vector3 W(float x, float y) { return new Vector3(x, 0f, y); }

        // ---- grade sheen: other players' worn grades arrive as bytes; the piece glow goes on their body root.
        static int BestGrade(byte[] a, byte[] b)
        {
            int m = 0;
            if (a != null) foreach (var g in a) if (g > m) m = g;
            if (b != null) foreach (var g in b) if (g > m) m = g;
            return m;
        }

        int SheenGradeFor(uint id)
        {
            if (id == S.MyId) return BestGrade(S.EquipGrades, null);
            byte[] g;
            return S.PlayerGrades.TryGetValue(id, out g) ? BestGrade(g, null) : 0;
        }

        static void ApplySheen(Entity e, int grade)
        {
            if (e == null || e.Go == null) return;
            var sh = e.Go.GetComponent<GradeSheen>();
            if (sh == null) sh = e.Go.AddComponent<GradeSheen>();
            sh.Set(grade);
        }

        void ApplyAura(Entity e)
        {
            if (e == null || e.Go == null) return;
            var wisp = e.Go.GetComponent<SpiritWisp>();
            if (wisp == null) wisp = e.Go.AddComponent<SpiritWisp>();
            SpiritAura a;
            if (S.SpiritAuras.TryGetValue(e.Id, out a)) wisp.Set(a.Vessel, a.Rank);
            else wisp.Set(0, 0);
        }

        /// A full snapshot (join, keyframe) rebuilds the view: anything not listed is forgotten.
        void ApplyFull(ulong tick, List<PlayerState> players, List<MobState> mobs)
        {
            if (tick <= _lastSnapTick) return;
            _lastSnapTick = tick;
            foreach (var e in Ents.Values) if (!e.IsNpc) e.Seen = false;
            foreach (var p in players)
            {
                Entity e;
                if (!Ents.TryGetValue(p.Id, out e))
                {
                    var go = Actors.Player(p.Id == S.MyId, p.Class, p.Look, p.App);
                    e = new Entity { Id = p.Id, Go = go, T = go.transform, Anim = go.GetComponent<ActorAnim>(), LookKey = LookKey(p.Look) };
                    Ents[p.Id] = e;
                    ApplySheen(e, SheenGradeFor(p.Id));
                    ApplyAura(e);
                }
                else
                {
                    // Dress the body again whenever what the server says you wear changes.
                    string key = LookKey(p.Look);
                    if (key != e.LookKey)
                    {
                        var pos = e.T.position; var rot = e.T.rotation;
                        Destroy(e.Go);
                        e.Go = Actors.Player(p.Id == S.MyId, p.Class, p.Look, p.App);
                        e.T = e.Go.transform; e.Anim = e.Go.GetComponent<ActorAnim>(); e.LookKey = key;
                        e.T.position = pos; e.T.rotation = rot;
                    }
                    ApplySheen(e, SheenGradeFor(p.Id));
                    ApplyAura(e);
                }
                if (p.Id != S.MyId && e.Anim != null) e.Anim.SetCombat(p.Look == null || p.Look.Length < 6 || (p.Look[5] & 8) == 0);   // others: stance rides in bit 3 of the weapon look byte
                e.Seen = true; e.Hp = p.Hp; e.MaxHp = p.MaxHp; e.Level = p.Level; e.Class = p.Class;
                TrackPos(e, W(p.X, p.Y));
            }
            foreach (var mo in mobs)
            {
                Entity e;
                if (!Ents.TryGetValue(mo.Id, out e))
                {
                    bool fx = mo.Kind >= 100;
                    var go = mo.Kind == 100 ? Actors.Turret() : mo.Kind == 101 ? Actors.ZoneFx(mo.MaxHp / 10f) : Actors.Mob(mo.Kind);
                    if (!fx) go.transform.localScale = Vector3.one * Actors.MobScale(mo.Kind);
                    e = new Entity { Id = mo.Id, Go = go, T = go.transform, Anim = go.GetComponent<ActorAnim>(), IsMob = !fx, IsFx = fx, Kind = mo.Kind };
                    MobKindInfo info;
                    if (S.MobKinds.TryGetValue(mo.Kind, out info)) { e.Name = info.Name; e.Level = info.Level; }
                    Ents[mo.Id] = e;
                }
                if (e.Anim != null && e.IsMob && mo.Hp < e.Hp && mo.Hp > 0) e.Anim.Flinch();
                e.Seen = true; e.Hp = mo.Hp; e.MaxHp = mo.MaxHp;
                if (e.IsFx) { TrackPos(e, W(mo.X, mo.Y)); continue; }
                NoteBossState(e, mo.State);
                if (e.State == 2 && e.PrevState != 2 && e.Anim != null) e.Anim.Lunge();
                TrackPos(e, W(mo.X, mo.Y));
            }
            List<uint> unseen = null;
            foreach (var kv in Ents)
                if (!kv.Value.IsNpc && !kv.Value.Seen) { if (unseen == null) unseen = new List<uint>(); unseen.Add(kv.Key); }
            if (unseen != null) foreach (var id in unseen) Forget(id);
        }

        /// A delta: only the entries that changed, plus the ids that left the view. Everything else stays as it was.
        void ApplyDelta(SnapshotDelta d)
        {
            if (d.Tick <= _lastSnapTick) return;
            _lastSnapTick = d.Tick;
            foreach (var p in d.Players) ApplyPlayerDelta(p);
            foreach (var m in d.Mobs) ApplyMobDelta(m);
            foreach (var id in d.Gone) Forget(id);
        }

        void ApplyPlayerDelta(PlayerDelta p)
        {
            Entity e;
            if (!Ents.TryGetValue(p.Id, out e))
            {
                byte[] look = p.Rest != null ? p.Rest.Look : null;
                byte[] app = p.Rest != null ? p.Rest.App : null;
                var go = Actors.Player(p.Id == S.MyId, p.Rest != null ? p.Rest.Class : (byte)0, look, app);
                e = new Entity { Id = p.Id, Go = go, T = go.transform, Anim = go.GetComponent<ActorAnim>(), LookKey = LookKey(look) };
                Ents[p.Id] = e;
                ApplySheen(e, SheenGradeFor(p.Id));
                ApplyAura(e);
            }
            else if (p.Rest != null)
            {
                string key = LookKey(p.Rest.Look);
                if (key != e.LookKey)
                {
                    var pos = e.T.position; var rot = e.T.rotation;
                    Destroy(e.Go);
                    e.Go = Actors.Player(p.Id == S.MyId, p.Rest.Class, p.Rest.Look, p.Rest.App);
                    e.T = e.Go.transform; e.Anim = e.Go.GetComponent<ActorAnim>(); e.LookKey = key;
                    e.T.position = pos; e.T.rotation = rot;
                }
                ApplySheen(e, SheenGradeFor(p.Id));
                ApplyAura(e);
            }
            if (p.Rest != null)
            {
                e.MaxHp = p.Rest.MaxHp; e.Level = p.Rest.Level; e.Class = p.Rest.Class;
                if (p.Id != S.MyId && e.Anim != null) e.Anim.SetCombat(p.Rest.Look == null || p.Rest.Look.Length < 6 || (p.Rest.Look[5] & 8) == 0);
            }
            e.Seen = true; e.Hp = p.Hp;
            TrackPos(e, W(p.X / 100f, p.Y / 100f));
        }

        void ApplyMobDelta(MobDelta m)
        {
            Entity e;
            if (!Ents.TryGetValue(m.Id, out e))
            {
                ushort kind = m.Rest != null ? m.Rest.Kind : (ushort)0;
                uint maxHp = m.Rest != null ? m.Rest.MaxHp : 1u;
                bool fx = kind >= 100;
                var go = kind == 100 ? Actors.Turret() : kind == 101 ? Actors.ZoneFx(maxHp / 10f) : Actors.Mob(kind);
                if (!fx) go.transform.localScale = Vector3.one * Actors.MobScale(kind);
                e = new Entity { Id = m.Id, Go = go, T = go.transform, Anim = go.GetComponent<ActorAnim>(), IsMob = !fx, IsFx = fx, Kind = kind };
                MobKindInfo info;
                if (S.MobKinds.TryGetValue(kind, out info)) { e.Name = info.Name; e.Level = info.Level; }
                Ents[m.Id] = e;
            }
            if (e.Anim != null && e.IsMob && m.Hp < e.Hp && m.Hp > 0) e.Anim.Flinch();
            e.Seen = true; e.Hp = m.Hp;
            if (m.Rest != null)
            {
                e.MaxHp = m.Rest.MaxHp;
                if (!e.IsFx)
                {
                    NoteBossState(e, m.Rest.State);
                    if (e.State == 2 && e.PrevState != 2 && e.Anim != null) e.Anim.Lunge();
                }
            }
            e.Target = W(m.X / 100f, m.Y / 100f);
            e.Track.Add(Time.time, e.Target);
        }

        /// Unpacks the state byte and, when a boss's phase steps up, fires the presentation moment.
        void NoteBossState(Entity e, byte packed)
        {
            byte before = e.Phase;
            UnpackState(e, packed);
            if (e.Phase > before && e.IsMob && MobIsBoss(e.Kind)) OnBossPhase(e, e.Phase);
        }

        /// Wire state byte: bits 0-1 AI state, bits 2-3 boss phase, bit 4 enrage timer started.
        static void UnpackState(Entity e, byte packed)
        {
            e.PrevState = e.State;
            e.State = (byte)(packed & 3);
            e.Phase = (byte)((packed >> 2) & 3);
            e.Enraged = (packed & 0x10) != 0;
        }

        /// Drop an entity the server says is gone (out of view, dead, or absent from a keyframe).
        void Forget(uint id)
        {
            Entity ge;
            if (!Ents.TryGetValue(id, out ge) || ge.IsNpc) return;
            if (ge.Go != null)
            {
                if (ge.IsMob && ge.Anim != null && ge.MaxHp > 0 && ge.Hp * 4 <= ge.MaxHp) { ge.Anim.Die(); Destroy(ge.Go, 1.3f); }
                else Destroy(ge.Go);
            }
            Ents.Remove(id);
            S.PlayerGrades.Remove(id);
            S.SpiritAuras.Remove(id);
            if (S.Target == id) S.Target = 0;
        }

        /// Records one authoritative position for an entity. The body itself is drawn from `Track` a fixed delay in
        /// the past, so this is the server's timeline, not the frame's.
        void TrackPos(Entity e, Vector3 p)
        {
            e.Target = p;
            e.Track.Add(Time.time, p);
        }

        static string LookKey(byte[] look)
        {
            if (look == null) return "";
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < look.Length; i++) sb.Append(i == 5 ? (look[i] & ~8) : look[i]).Append(',');
            return sb.ToString();
        }

        void UpdateEntities(float dt)
        {
            float k = 1f - Mathf.Exp(-14f * dt);
            float localK = 1f - Mathf.Exp(-24f * dt);   // the server already costs a round trip; do not smooth on top
            float renderAt = Time.time - SnapshotTrack.RenderDelay;
            var me = MeEnt;
            foreach (var kv in Ents)
            {
                var e = kv.Value;
                if (e.T == null) continue;
                var prev = e.T.position;
                Vector3 cur = prev;
                // Everyone but the local player is drawn from the buffered server timeline: two packets surround
                // every frame, so the body glides at the server's own speed instead of easing toward a point and
                // stalling between packets. The local player keeps the direct ease, because added delay is felt.
                Vector3 vel = Vector3.zero;
                bool snapped = !e.Initialised || (new Vector2(e.Target.x - prev.x, e.Target.z - prev.z)).sqrMagnitude > 900f;
                bool interpolated = false;
                if (!snapped && e.Id != S.MyId) interpolated = e.Track.Sample(renderAt, 0.12f, out cur, out vel);
                if (snapped) { cur = e.Target; e.Initialised = true; }
                else if (!interpolated) cur = Vector3.Lerp(prev, e.Target, e.Id == S.MyId ? localK : k);
                cur.y = Ground.Y(cur.x, cur.z); // the server is flat; the client lays the world's relief under everything
                e.T.position = cur;
                var d = e.T.position - prev; d.y = 0f;
                // Animation speed comes from the authoritative velocity when there is one, not from how far this
                // particular frame moved: a hitch in frame time then changes drawing, not the walk cycle.
                Vector3 move = interpolated ? new Vector3(vel.x, 0f, vel.z) : d / Mathf.Max(1e-4f, dt);
                bool moving = move.magnitude > 0.5f;
                if (e.Anim != null) { e.Anim.Moving = moving; e.Anim.Speed = moving ? move.magnitude : 0f; }
                if (e.Id == S.MyId && moving && Time.time >= _nextStep && !S.Dead)
                {
                    var fp = e.T.position;
                    var foot = Ground.FootAt(fp.x, fp.z);
                    _sfx.Play(Sfx.Step(foot), 0.3f);
                    if (foot != Foot.Stone) _vfx.Dust(fp, DustTint(foot));   // paved ground scuffs no dust
                    // Steps land by distance covered, not on a fixed clock: a run lengthens the stride a little and
                    // shortens the gap a lot, so the boots stay in time with the legs instead of pattering slower
                    // than the body is travelling. The constant is the stride at rest plus its growth with speed.
                    float spd = Mathf.Max(1f, d.magnitude / dt);
                    _nextStep = Time.time + Mathf.Clamp((0.85f + 0.08f * spd) / spd, 0.18f, 0.5f);
                }
                // Animals and raiders scuff the ground too, but only close enough to read, and quietly: the step
                // sound stays the player's, or a camp six bodies deep turns every fight into a stampede.
                else if (moving && e.IsMob && me != null && me.T != null && !S.Dead)
                {
                    var dp = e.T.position - me.T.position; dp.y = 0f;
                    if (dp.sqrMagnitude < 20f * 20f)
                    {
                        float due; _mobStep.TryGetValue(e.Id, out due);
                        if (Time.time >= due)
                        {
                            var bf = Ground.FootAt(e.T.position.x, e.T.position.z);
                            if (bf != Foot.Stone) _vfx.Dust(e.T.position, DustTint(bf), 2);
                            // Ids are not reused, so a long session would leave a clock behind for every mob ever
                            // seen; the table only needs the bodies walking right now.
                            if (_mobStep.Count > 200) _mobStep.Clear();
                            _mobStep[e.Id] = Time.time + 0.42f;
                        }
                    }
                }
                if (e.IsMob && e.State == 2 && me != null && me.T != null)
                {
                    var toMe = me.T.position - e.T.position; toMe.y = 0f;
                    if (toMe.sqrMagnitude > 0.01f) e.T.rotation = Quaternion.Slerp(e.T.rotation, Quaternion.LookRotation(toMe), 12f * dt);
                }
                else if (moving) e.T.rotation = Quaternion.Slerp(e.T.rotation, Quaternion.LookRotation(d), 10f * dt);
                else if (e.IsNpc && me != null && me.T != null)
                {
                    var toMe = me.T.position - e.T.position; toMe.y = 0f;
                    if (toMe.sqrMagnitude < 100f && toMe.sqrMagnitude > 0.01f) e.T.rotation = Quaternion.Slerp(e.T.rotation, Quaternion.LookRotation(toMe), 4f * dt);
                }
            }
            if (me != null && me.Anim != null) me.Anim.Dead = S.Dead;
            UpdateTargetRing();
        }

        void UpdateTargetRing()
        {
            Entity t = null;
            if (S.Target != 0) Ents.TryGetValue(S.Target, out t);
            if (t == null || t.T == null) { if (_targetRing != null) _targetRing.SetActive(false); return; }
            if (_targetRing == null)
            {
                _targetRing = Art.Cyl(null, Vector3.zero, new Vector3(2f, 0.02f, 2f), Art.Ghost(new Color(1f, 0.85f, 0.2f, 0.55f)));
                _targetRing.name = "TargetRing";
            }
            _targetRing.SetActive(true);
            float s = t.Kind == 8 ? 9f : t.Kind == 3 ? 2.6f : t.Kind == 7 ? 2.4f : 1.9f;
            _targetRing.transform.position = new Vector3(t.T.position.x, 0.08f, t.T.position.z);
            _targetRing.transform.localScale = new Vector3(s, 0.01f, s);
        }

        // ------------------------------------------------------------------ input

        void HandleInput()
        {
            // Chat steals the keyboard: letters type into the field, the character stands still, nothing else opens.
            if (S.ChatOpen)
            {
                if (Inp.Down(KeyCode.Escape)) { S.ChatOpen = false; S.ChatText = ""; S.ChatNpcId = 0; S.ChatNpcName = ""; }
                else if (Inp.Down(KeyCode.Return))
                {
                    string text = S.ChatText.Trim();
                    if (text.Length > 0)
                    {
                        // Enter beside an NPC asks that NPC; anywhere else the line is zone chat.
                        bool npcNear = false;
                        if (S.ChatNpcId != 0 && Ents.TryGetValue(S.ChatNpcId, out var npcEnt) && npcEnt.T != null)
                        {
                            var d = npcEnt.T.position - MeEnt.T.position;
                            d.y = 0f;
                            npcNear = d.magnitude <= 5f;
                        }
                        if (npcNear) _net.SendAsk(S.ChatNpcId, text);
                        else _net.SendChat(text);
                    }
                    S.ChatOpen = false; S.ChatText = ""; S.ChatNpcId = 0; S.ChatNpcName = "";
                }
                return;
            }
            // The trade kepeng field owns the keyboard while it has focus: Enter commits its number, letters are
            // not movement, and Esc is the field's own way out. Hud clears the flag when focus leaves.
            if (S.TradeTyping)
            {
                if (Inp.Down(KeyCode.Escape)) Hud.StopTradeTyping(S);
                return;
            }
            if (S.Dialogue == null && !S.Dead && Inp.Down(KeyCode.Return))
            {
                S.ChatOpen = true; S.ChatText = "";
                S.ChatNpcId = NearestNpc(4.5f);
                S.ChatNpcName = S.ChatNpcId != 0 && Ents.TryGetValue(S.ChatNpcId, out var near) ? near.Name : "";
                Hud.OpenChat();
                return;
            }
            var me = MeEnt;
            // Camera control: right-drag (or middle-drag) orbits using the cursor position delta, arrow keys orbit too.
            bool drag = Inp.MouseHeld(1) || Inp.MouseHeld(2);
            var mp = Inp.MousePos();
            if (drag && _hadMouse)
            {
                var dl = mp - _lastMouse;
                if (dl.sqrMagnitude < 90000f)   // ignore warps
                {
                    var ax = Inp.MouseDelta();
                    // pixels (screen y grows upward): 0.25 deg per pixel; fall back to the axis delta when positions do not change (locked cursor)
                    float dx = Mathf.Abs(dl.x) > 0.01f ? dl.x * 0.25f : ax.x * 1.6f, dy = Mathf.Abs(dl.y) > 0.01f ? dl.y * 0.2f : ax.y * 1.2f;
                    _yaw += dx; _pitch = Mathf.Clamp(_pitch - dy, -25f, 88f);
                }
            }
            _lastMouse = mp; _hadMouse = true;
            float kdt = Time.deltaTime * 90f;
            // Q / E turn the camera around the character (left / right) and never touch the up-down angle
            float qe = Time.deltaTime * 120f;
            if (Inp.Held(KeyCode.Q)) _yaw -= qe;
            if (Inp.Held(KeyCode.E)) _yaw += qe;
            if (Inp.Held(KeyCode.LeftArrow)) _yaw -= kdt;
            if (Inp.Held(KeyCode.RightArrow)) _yaw += kdt;
            if (Inp.Held(KeyCode.UpArrow)) _pitch = Mathf.Clamp(_pitch + kdt * 0.6f, -25f, 88f);
            if (Inp.Held(KeyCode.DownArrow)) _pitch = Mathf.Clamp(_pitch - kdt * 0.6f, -25f, 88f);
            _dist = Mathf.Clamp(_dist - Inp.Scroll() * 1.5f, System.Environment.GetEnvironmentVariable("LEMURIAN_CAM") != null ? 0.2f : 1.6f, 45f);

            if (Inp.Down(KeyCode.F1)) S.ShowHelp = !S.ShowHelp;
            if (Inp.Down(KeyCode.I)) { bool any = false; foreach (var b in S.BagOpen) any |= b; if (any) { for (int b = 0; b < 5; b++) S.BagOpen[b] = false; } else S.BagOpen[0] = true; }
            S.ShowInventory = S.BagOpen[0];
            if (S.JobOpen)
            {
                var jn = me != null && me.T != null && S.JobInfo != null ? NpcEntityNear(S.JobInfo.Npc) : null;
                if (jn == null || Vector3.Distance(jn.T.position, me.T.position) > 9f) S.JobOpen = false;
            }
            if (S.ShopOpen)
            {
                // the trader window closes when you walk away from the trader
                var tn = me != null && me.T != null ? NpcEntityNear(S.ShopNpc) : null;
                if (tn == null || Vector3.Distance(tn.T.position, me.T.position) > 9f) CloseShop();
                else for (int b = 0; b < S.Bags; b++) if (!S.BagOpen[b] && b == 0) S.BagOpen[0] = true;
            }
            if (Inp.Down(KeyCode.Y))
            {
                // Y answers a party invitation when one is on the table; otherwise it opens the auto-battle sheet.
                if (S.PartyInviteFrom != 0) AcceptParty();
                else S.ShowAuto = !S.ShowAuto;
            }
            if (Inp.Down(KeyCode.N) && S.PartyInviteFrom != 0) DeclineParty();
            if (Inp.Down(KeyCode.Backspace) && S.InParty) LeaveParty();
            if (Inp.Down(KeyCode.P)) RequestPartyInvite();
            if (Inp.Down(KeyCode.M)) S.ShowMap = !S.ShowMap;
            if (Inp.Down(KeyCode.K)) S.ShowSkills = !S.ShowSkills;
            if (Inp.Down(KeyCode.Alpha5)) QuickUse(0);
            if (Inp.Down(KeyCode.Alpha6)) QuickUse(1);
            if (Inp.Down(KeyCode.Alpha7)) QuickUse(2);
            bool wantRun = Inp.Held(KeyCode.LeftShift);
            if (wantRun != _sentRun) { _sentRun = wantRun; _net.SendRun(wantRun); }
            if (Inp.Down(KeyCode.C)) S.ShowEquipment = !S.ShowEquipment;
            if (Inp.Down(KeyCode.O)) S.ShowOptions = !S.ShowOptions;
            if (Inp.Down(KeyCode.X)) S.Combat = !S.Combat;
            { var gme = MeEnt; if (gme != null && gme.Anim != null && !S.Dead && S.Dialogue == null) { if (Inp.Down(KeyCode.Z)) gme.Anim.Gesture(1); else if (Inp.Down(KeyCode.B)) gme.Anim.Gesture(2); else if (Inp.Down(KeyCode.G)) gme.Anim.Gesture(3); } }
            if (Inp.Down(KeyCode.L)) S.ShowQuests = !S.ShowQuests;
            if (Inp.Down(KeyCode.Escape))
            {
                // A trade is the nearest thing to the player, so it closes first: Esc withdraws from the table.
                if (S.Trading) CancelTrade();
                else if (S.InviteFrom != 0) DeclineTrade();
                else if (S.PartyInviteFrom != 0) DeclineParty();
                else if (S.Dialogue != null) CloseDialogue();
                else { CloseShop(); S.JobOpen = false; S.ShowAuto = false; S.ShowSkills = false; S.ShowMap = false; for (int b = 0; b < 5; b++) S.BagOpen[b] = false; S.ShowInventory = false; S.ShowQuests = false; S.ShowHelp = false; S.ShowOptions = false; }
            }
            if (S.Dialogue != null && S.Dialogue.Action == 3)
            {
                if (Inp.Down(KeyCode.Alpha1)) Choose(S.Dialogue.Quest, 0);
                else if (Inp.Down(KeyCode.Alpha2)) Choose(S.Dialogue.Quest, 1);
            }
            if (S.Dialogue != null && Inp.Down(KeyCode.Return))
            {
                if (S.Dialogue.Action == 1) AcceptQuest();
                else if (S.Dialogue.Action == 2) TurnInQuest();
                else CloseDialogue();
            }

            // Movement relative to the camera. Server (x, y) = Unity (x, z).
            Vector2 dir = Vector2.zero;
            if (_auto) dir = AutoStep();
            else if (!S.Dead)
            {
                float v = (Inp.Held(KeyCode.W) ? 1f : 0f) - (Inp.Held(KeyCode.S) ? 1f : 0f);
                float hz = (Inp.Held(KeyCode.D) ? 1f : 0f) - (Inp.Held(KeyCode.A) ? 1f : 0f);
                float yr = _yaw * Mathf.Deg2Rad;
                var fwd = new Vector2(Mathf.Sin(yr), Mathf.Cos(yr));
                var right = new Vector2(Mathf.Cos(yr), -Mathf.Sin(yr));
                dir = fwd * v + right * hz;
                if (dir.sqrMagnitude > 1f) dir.Normalize();
            }
            // Dev switch `LEMURIAN_AUTOWALK`: walks the body forward on its own so footfall effects can be caught in
            // a still without a hand on the keyboard.
            if (Environment.GetEnvironmentVariable("LEMURIAN_AUTOWALK") != null) dir = new Vector2(Mathf.Sin(_yaw * Mathf.Deg2Rad), Mathf.Cos(_yaw * Mathf.Deg2Rad));
            if (Time.time >= _nextInput)
            {
                _nextInput = Time.time + 0.05f;
                if ((dir - _lastDir).sqrMagnitude > 0.0004f || Time.time - _lastSend > 0.4f)
                {
                    _net.SendInput(dir.x, dir.y);
                    _lastDir = dir; _lastSend = Time.time;
                }
            }

            if (S.Dead || _auto) return;

            // Space is the plain attack in the hand; 1-4 stay the skills.
            if (Inp.Down(KeyCode.Space)) BasicAttack();
            if (Inp.Down(KeyCode.Alpha1)) UseSlot(0);
            if (Inp.Down(KeyCode.Alpha2)) UseSlot(1);
            if (Inp.Down(KeyCode.Alpha3)) UseSlot(2);
            if (Inp.Down(KeyCode.Alpha4) || Inp.Down(KeyCode.H)) UseSkillById(900);
            if (Inp.Down(KeyCode.Tab)) CycleTarget();
            if (Inp.Down(KeyCode.F)) Interact();

            if (Inp.MouseDown(0) && S.Dialogue == null && !S.ShowQuests && !S.ShowEquipment && !Hud.OverPanel(Inp.MousePos())) ClickWorld(Inp.MousePos());

            // Walking away ends a conversation.
            if (S.Dialogue != null && me != null && me.T != null)
            {
                Entity npc;
                if (Ents.TryGetValue(S.Dialogue.Npc, out npc) && npc.T != null && Vector3.Distance(npc.T.position, me.T.position) > 9f) S.Dialogue = null;
            }
        }

        float _autoHeal;

        /// Verification autopilot (env LEMURIAN_AUTOPLAY=1): plays the whole starter line, walking to the target the
        /// server puts in the quest log. Same code paths as a player.
        Vector2 AutoStep()
        {
            S.ShowHelp = false;
            var me = MeEnt;
            if (me == null || me.T == null || S.Dead) return Vector2.zero;
            Vector3 p = me.T.position;
            QuestLog q = S.Quests.Count > 0 ? S.Quests[0] : null;
            if (S.Dialogue != null)
            {
                if (Time.time - _autoTalk > 3f)
                {
                    if (S.Dialogue.Action == 1) AcceptQuest();
                    else if (S.Dialogue.Action == 2) TurnInQuest();
                    else if (S.Dialogue.Action == 3) Choose(S.Dialogue.Quest, 0); // Strand choice: bury the dead
                    else CloseDialogue();
                }
                return Vector2.zero;
            }
            if (q == null || q.Status == 1)
            {
                Entity npc = null; float nd = 1e9f;
                foreach (var kv in Ents)
                {
                    var e = kv.Value;
                    if (!e.IsNpc || e.T == null || (e.Marker != 1 && e.Marker != 2)) continue;
                    float d0 = Vector3.Distance(e.T.position, p);
                    if (d0 < nd) { nd = d0; npc = e; }
                }
                if (npc == null) return Vector2.zero;
                var d = npc.T.position - p; d.y = 0f;
                if (d.magnitude > 3.2f) return new Vector2(d.x, d.z).normalized;
                if (Time.time - _autoTalk > 1.2f) { _net.SendInteract(npc.Id); _autoTalk = Time.time; }
                return Vector2.zero;
            }
            // The server now sends where the step wants us: the node, the next banner, the nearest hunted mob,
            // or the giver. Walk there, then interact (channel), fight (kill/collect) or simply arrive (reach/run).
            Vector3 tp = q.Radius > 0f ? new Vector3(q.X, 0f, q.Y) : p;
            var toTarget = tp - p; toTarget.y = 0f;
            if (q.Radius > 0f && toTarget.magnitude > Mathf.Max(2.2f, q.Radius * 0.4f))
                return new Vector2(toTarget.x, toTarget.z).normalized;
            // At a listening node, clear the room first; damage breaks the ten-breath channel.
            bool atNode = false; NodeInfo node = default(NodeInfo);
            foreach (var n in S.Nodes)
                if (Vector2.Distance(new Vector2(n.X, n.Y), new Vector2(p.x, p.z)) < 4.5f) { atNode = true; node = n; break; }
            if (S.Me.MaxHp > 0 && S.Me.Hp * 3 < S.Me.MaxHp && Time.time - _autoHeal > 2f)
            {
                _autoHeal = Time.time;
                UseSkillById(900); // Jamu
            }
            SkillInfo attack = default(SkillInfo); bool haveAttack = false;
            foreach (var sk in Hotbar) if (sk.Target == 1 && sk.Level == 1) { attack = sk; haveAttack = true; break; }
            if (!haveAttack) return Vector2.zero;
            Vector3 focus = atNode ? p : tp;
            float reach = atNode ? 12f : 30f;
            Entity best = null; float bd = 1e9f;
            foreach (var kv in Ents)
            {
                var e = kv.Value;
                if (!e.IsMob || e.Hp == 0 || e.T == null) continue;
                float dd = Vector3.Distance(e.T.position, focus);
                if (dd < bd) { bd = dd; best = e; }
            }
            if (atNode && (best == null || bd > reach))
            {
                if (Time.time - _autoTalk > 1.2f) { _net.SendInteract(node.Id); _autoTalk = Time.time; }
                return Vector2.zero;
            }
            if (best == null || bd > reach) return Vector2.zero;
            S.Target = best.Id;
            var dv = best.T.position - p; dv.y = 0f;
            float stop = Mathf.Min(11f, attack.Range - 0.8f);
            if (dv.magnitude > stop) return new Vector2(dv.x, dv.z).normalized;
            UseSkill(attack);
            return Vector2.zero;
        }

        void UseSlot(int i) { UseBarSlot(i); }

        /// Click or key a hotbar slot. Empty slots do nothing.
        public void UseBarSlot(int i)
        {
            if (i < 0 || i >= Bar.Length || Bar[i] == 0) return;
            UseSkillById(Bar[i]);
        }

        /// Drag a skill onto a slot. If the same skill already sits elsewhere, the displaced skill takes that
        /// slot instead of vanishing; the arrangement is saved for this client.
        public void AssignBar(int slot, ushort id)
        {
            if (!HotbarLayout.Assign(Bar, slot, id)) return;
            PlayerPrefs.SetString(BarPref, HotbarLayout.Store(Bar));
            PlayerPrefs.Save();
        }

        void RebuildBar()
        {
            var known = new List<ushort>();
            foreach (var sk in Hotbar) known.Add(sk.Id);
            var slots = HotbarLayout.Resolve(known, PlayerPrefs.GetString(BarPref, ""));
            System.Array.Copy(slots, Bar, Bar.Length);
        }

        void UseSkillById(ushort id)
        {
            foreach (var s in Hotbar) if (s.Id == id) { UseSkill(s); return; }
        }

        float _nextBasic;

        /// Reach in metres and pace in seconds of the plain attack, mirroring the server's BASIC_ATTACK table
        /// (content/gear.rs). The server is the judge of the blow; this only picks the target, plays the swing
        /// and keeps the local cooldown so the key cannot flood the wire.
        static float BasicRange(int wt)
        {
            switch (wt)
            {
                case 0: return 3.0f; case 1: return 3.5f; case 2: return 14f; case 3: return 12f;
                case 4: return 3.2f; case 5: return 10f; case 6: return 5.0f; case 7: return 6.0f;
                default: return 8f;   // bare hand
            }
        }
        static float BasicCd(int wt)
        {
            switch (wt)
            {
                case 0: return 0.5f; case 1: return 0.8f; case 2: return 1.2f; case 3: return 0.8f;
                case 4: return 1.5f; case 5: return 1.0f; case 6: return 0.7f; case 7: return 0.7f;
                default: return 1.0f;
            }
        }

        /// The plain attack: no skill, no resource, just the weapon in hand. Stabs, cuts, looses or fires
        /// depending on what is held, and turns the body to the target so the blow reads.
        void BasicAttack()
        {
            var me = MeEnt;
            if (me == null || me.T == null) return;
            if (Time.time < _nextBasic) return;
            bool armed = S.Equipped.Length > 5 && S.Equipped[5] != 0;
            int wt = armed ? MyWeaponType() : -1;   // bare hand: the server's 8 m, 1 s, fist; MyWeaponType would call it a knife
            uint target = ResolveTarget(BasicRange(wt), me);
            if (target == 0) return;
            Entity tEnt;
            if (Ents.TryGetValue(target, out tEnt) && tEnt.T != null)
            {
                var flat = tEnt.T.position - me.T.position; flat.y = 0f;
                if (flat.sqrMagnitude > 0.01f) me.T.rotation = Quaternion.LookRotation(flat);
            }
            _net.SendAttack(target);
            S.Combat = true;
            if (me.Anim != null) me.Anim.BasicAttack(wt, BasicCd(wt));
            _nextBasic = Time.time + BasicCd(wt);
        }

        void UseSkill(SkillInfo sk)
        {
            var me = MeEnt;
            if (me == null || me.T == null) return;
            bool spec = sk.Id >= 1000;
            if (S.Me.Level < sk.Level || (spec && S.Me.JobTier < (sk.Level >= 40 ? 3 : 2))) { S.AddLog(sk.Name + " unlocks at level " + sk.Level + (spec ? " with a specialist job." : "."), 4); return; }
            float end;
            if (S.CdEnd.TryGetValue(sk.Id, out end) && end > Time.time) return;
            if (S.Me.Resource < sk.Cost) { S.AddLog("Not enough " + (me.Class >= 4 ? "Heat" : "Charge") + ".", 4); return; }
            uint target = 0;
            Entity tEnt = null;
            if (sk.Target == 1)
            {
                target = ResolveTarget(sk.Range, me);
                if (target == 0) return;
                tEnt = Ents[target];
                var flat = tEnt.T.position - me.T.position; flat.y = 0;
                if (flat.sqrMagnitude > 0.01f) me.T.rotation = Quaternion.LookRotation(flat);
            }
            else if (sk.Target == 2)
            {
                target = S.MyId;
                Entity f;
                if (S.Target != 0 && Ents.TryGetValue(S.Target, out f) && !f.IsMob && !f.IsNpc && !f.IsFx && f.T != null && Vector3.Distance(f.T.position, me.T.position) <= sk.Range) { target = f.Id; tEnt = f; }
            }
            _net.SendCast(sk.Id, target);
            if (me.Anim != null) { S.Combat = true; me.Anim.Cast(sk.Id); }
            S.CdEnd[sk.Id] = Time.time + sk.CooldownMs / 1000f;
            S.CdLen[sk.Id] = sk.CooldownMs / 1000f;
            PlaySkillFx(sk, me, tEnt);
        }

        /// Local feedback the moment a skill is sent. The server stays the judge of what actually happens.
        void PlaySkillFx(SkillInfo sk, Entity me, Entity t)
        {
            Vector3 mp = me.T.position, tp = t != null && t.T != null ? t.T.position : mp;
            Color fire = new Color(1f, 0.55f, 0.18f), cyan = new Color(0.4f, 1f, 1f);
            // Base-job skills use the job's own school: 1xx Blade steel, 2xx Bolt gunplay, 3xx Weave art.
            // The release is instant so the local hit reads before the server snapshot arrives.
            Vector3 fwd = me.T.forward;
            Color own = me.Class >= 4 ? fire : cyan;
            switch (sk.Id)
            {
                case 101: _sfx.Play("hit"); _vfx.Burst(mp + fwd * 1.6f + Vector3.up, own, 12, 4f); _vfx.FlashAt(mp + fwd * 1.6f + Vector3.up, own, 2f, 0.12f, 5f); break;
                case 102: _sfx.Play("beam", 0.6f); _vfx.RingPulse(mp + fwd * 2f, own, 4f, 0.5f); _vfx.Burst(mp + fwd * 2.5f + Vector3.up, own, 18, 5f); break;
                case 103: _sfx.Play("overclock", 0.6f); _vfx.Zap(mp + Vector3.up, mp + fwd * 9f + Vector3.up, own, 0.14f, 0.2f); _vfx.RingPulse(mp, own, 2.4f, 0.5f); break;
                case 201: _sfx.Play("zap", 0.7f); if (t != null) { _vfx.Zap(mp + Vector3.up * 1.5f, tp + Vector3.up, new Color(0.55f, 0.95f, 1f), 0.1f, 0.18f); _vfx.FlashAt(tp + Vector3.up, new Color(0.55f, 0.95f, 1f), 1.8f, 0.12f); } break;
                case 202: _sfx.Play("beam", 0.7f); if (t != null) { _vfx.Zap(mp + Vector3.up * 1.5f, tp + Vector3.up, new Color(0.55f, 0.95f, 1f), 0.18f, 0.25f); _vfx.RingPulse(tp, new Color(0.55f, 0.95f, 1f), 3f, 0.5f); } break;
                case 203: _sfx.Play("overclock", 0.6f); _vfx.RingPulse(mp + fwd * 3f, new Color(1f, 0.8f, 0.35f), 3.6f, 0.5f); _vfx.Burst(mp + fwd * 3f + Vector3.up, new Color(1f, 0.8f, 0.35f), 16, 5f); break;
                case 301: _sfx.Play("zap", 0.7f); if (t != null) { _vfx.Zap(mp + Vector3.up * 1.7f, tp + Vector3.up, cyan, 0.12f, 0.18f); _vfx.FlashAt(tp + Vector3.up, cyan, 2f, 0.12f); } break;
                case 302: _sfx.Play("beam", 0.8f); _vfx.RingPulse(tp, own, 4.5f, 0.6f); if (t != null) { _vfx.Burst(tp + Vector3.up, own, 20, 4.5f); _vfx.FlashAt(tp + Vector3.up, own, 3f, 0.18f, 8f); } break;
                case 303: _sfx.Play("beam", 0.8f); if (t != null) { _vfx.Zap(mp + Vector3.up * 1.7f, tp + Vector3.up, own, 0.2f, 0.28f); _vfx.RingPulse(tp, own, 3.4f, 0.55f); _vfx.FlashAt(tp + Vector3.up, own, 2.8f, 0.16f); } break;
                case 900: _sfx.Play("jamu"); _vfx.RingPulse(mp, new Color(1f, 0.85f, 0.3f), 3f, 0.9f); break;
            }
        }

        /// Selected target if alive and near enough, else the nearest hostile in range. 0 if none (with a hint).
        uint ResolveTarget(float range, Entity me)
        {
            Entity t;
            if (S.Target != 0 && Ents.TryGetValue(S.Target, out t) && t.IsMob && t.T != null)
            {
                float d = Vector3.Distance(t.T.position, me.T.position);
                if (d <= range) return t.Id;
                S.AddLog("Target is too far away.", 4);
                return 0;
            }
            uint best = 0; float bd = range;
            foreach (var kv in Ents)
            {
                var e = kv.Value;
                if (!e.IsMob || e.T == null || e.Hp == 0) continue;
                float d = Vector3.Distance(e.T.position, me.T.position);
                if (d <= bd) { bd = d; best = e.Id; }
            }
            if (best == 0) S.AddLog("No target in range.", 4);
            else S.Target = best;
            return best;
        }

        void CycleTarget()
        {
            var me = MeEnt;
            if (me == null || me.T == null) return;
            var list = new List<Entity>();
            foreach (var kv in Ents) if (kv.Value.IsMob && kv.Value.T != null && Vector3.Distance(kv.Value.T.position, me.T.position) < 40f) list.Add(kv.Value);
            if (list.Count == 0) { S.Target = 0; return; }
            list.Sort((a, b) => Vector3.Distance(a.T.position, me.T.position).CompareTo(Vector3.Distance(b.T.position, me.T.position)));
            int cur = list.FindIndex(x => x.Id == S.Target);
            S.Target = list[(cur + 1) % list.Count].Id;
        }

        void ClickWorld(Vector2 mouse)
        {
            Entity best = null; float bd = 70f;
            foreach (var kv in Ents)
            {
                var e = kv.Value;
                if (e.T == null || e.Id == S.MyId || e.IsFx) continue;
                var sp = Cam.WorldToScreenPoint(e.T.position + Vector3.up * (e.Kind == 8 ? 5f : 1.2f));
                if (sp.z < 0) continue;
                float d = Vector2.Distance(new Vector2(sp.x, sp.y), mouse);
                if (d < bd) { bd = d; best = e; }
            }
            if (best == null) { S.Target = 0; return; }
            if (best.IsMob) S.Target = best.Id;
            else if (!best.IsNpc && !best.IsFx) S.Target = best.Id; // allies for Field Repair / Bulwark Link
            else if (best.IsNpc)
            {
                var me = MeEnt;
                if (me != null && me.T != null && Vector3.Distance(me.T.position, best.T.position) <= 6.5f) _net.SendInteract(best.Id);
                else S.AddLog(best.Name + " is too far away.", 4);
            }
        }

        void Interact()
        {
            var me = MeEnt;
            if (me == null || me.T == null) return;
            Entity npc = null; float bd = 6.5f;
            foreach (var kv in Ents)
            {
                if (!kv.Value.IsNpc || kv.Value.T == null) continue;
                float d = Vector3.Distance(kv.Value.T.position, me.T.position);
                if (d < bd) { bd = d; npc = kv.Value; }
            }
            if (npc != null) { _net.SendInteract(npc.Id); return; }
            foreach (var n in S.Nodes)
                if (Vector2.Distance(new Vector2(n.X, n.Y), new Vector2(me.T.position.x, me.T.position.z)) < 4.5f) { _net.SendInteract(n.Id); return; }
            S.AddLog("Nothing nearby to interact with.", 0);
        }

        public void AcceptQuest()
        {
            if (S.Dialogue == null) return;
            _net.SendAccept(S.Dialogue.Quest);
            S.Dialogue = null;
        }

        public void TurnInQuest()
        {
            if (S.Dialogue == null) return;
            _net.SendTurnIn(S.Dialogue.Quest);
            S.Dialogue = null;
        }

        public void CloseDialogue() { S.Dialogue = null; }
        /// Wear the bag piece with this instance id.
        public void EquipItem(uint uid) { if (uid != 0) _net.SendEquip(uid); }
        Entity NpcEntityNear(ushort npcId) { Entity e; return Ents.TryGetValue(3000000u + npcId, out e) ? e : null; }

        public void Buy(uint item, int count) { _net.SendBuy(S.ShopNpc, item, (ushort)count); }
        public void SellSlot(int slot, int count) { if (slot >= 0 && slot < S.Items.Count) _net.SendSell(S.ShopNpc, S.Items[slot].Uid, (ushort)count); }
        public void CloseShop()
        {
            // Keep the rules: tooltips and the equipment sheet need the percentages away from the counter.
            S.ShopOpen = false; S.PandeShop = false; S.AttunePlace = -1; S.AttuneIndex = -1;
        }

        /// Sends one attunement attempt at the strip's target. The Pande's tables and the server decide the rest.
        public void Attune()
        {
            if (!S.ShopOpen || !S.PandeShop || S.Rules == null || S.AttuneIndex < 0) return;
            uint uid = S.UidAt(S.AttunePlace, S.AttuneIndex);
            if (uid == 0) return;
            _net.SendAttune(S.ShopNpc, uid);
        }
        /// Bind (0), release (1) or the weekly rite (2) at the people's listening site. The server checks place,
        /// distance, calm, grain and the week; a refusal spends nothing.
        public void Spirit(byte action)
        {
            if (S.SpiritRules == null || S.SpiritRules.Site == 0) return;
            _net.SendSpirit(S.SpiritRules.Site, action);
        }

        // ------------------------------------------------------------------ player trading
        // The client only sends intent. Every rule (range, worn pieces, quest items, kepeng, bag space,
        // cancellation) lives in the server, which answers with TradeState or TradeClosed.

        /// True when `e` is another player's body, not a mob, an NPC, an effect or yourself.
        static bool IsOtherPlayer(GameState s, Entity e)
        {
            return e != null && e.T != null && !e.IsMob && !e.IsNpc && !e.IsFx && e.Id != s.MyId;
        }

        /// Ask the player under the target ring to trade. Anything else gets a word instead of a packet.
        public void RequestTrade()
        {
            Entity e;
            if (S.Target == 0 || !Ents.TryGetValue(S.Target, out e) || !IsOtherPlayer(S, e))
            { S.AddLog("Click another player first, then ask to trade.", 4); return; }
            _net.SendTradeInvite(S.Target);
            S.AddLog("Asking " + e.Name + " to trade...", 2);
        }

        public void AcceptTrade()
        {
            if (S.InviteFrom == 0) return;
            uint from = S.InviteFrom;
            S.InviteFrom = 0; S.InviteName = "";
            _net.SendTradeAccept(from);
        }

        public void DeclineTrade()
        {
            if (S.InviteFrom == 0) return;
            S.InviteFrom = 0; S.InviteName = "";
            _net.SendTradeCancel();
        }

        // ------------------------------------------------------------------ parties
        // As with trading, the client sends intent only: the server checks who may invite, the cap of four,
        // range of the kill credit and the leader's succession, and answers with PartyState.

        /// Invite the player under the target ring into your party (you lead it if it forms).
        public void RequestPartyInvite()
        {
            Entity e;
            if (S.Target == 0 || !Ents.TryGetValue(S.Target, out e) || !IsOtherPlayer(S, e))
            { S.AddLog("Click another player first, then invite them to your party.", 4); return; }
            _net.SendPartyInvite(S.Target);
            S.AddLog("Inviting " + e.Name + " to the party...", 2);
        }

        public void AcceptParty()
        {
            if (S.PartyInviteFrom == 0) return;
            uint from = S.PartyInviteFrom;
            S.PartyInviteFrom = 0; S.PartyInviteName = "";
            _net.SendPartyAccept(from);
        }

        public void DeclineParty()
        {
            if (S.PartyInviteFrom == 0) return;
            S.PartyInviteFrom = 0; S.PartyInviteName = "";
            _net.SendPartyLeave();
        }

        public void LeaveParty()
        {
            if (!S.InParty) return;
            _net.SendPartyLeave();
        }

        /// Put a bag entry on your side of the table, or take it back. The server checks it is not worn or a quest item.
        public void OfferItem(uint uid) { if (S.Trading && uid != 0) _net.SendTradeOffer(uid); }
        public void WithdrawItem(uint uid) { if (S.Trading && uid != 0) _net.SendTradeWithdraw(uid); }
        public void SetTradeKepeng(ulong amount) { if (S.Trading) _net.SendTradeKepeng(amount); }
        public void LockTrade(bool on) { if (S.Trading) _net.SendTradeLock(on); }
        public void CancelTrade() { if (S.Trading) _net.SendTradeCancel(); }

        public void ToggleSpirit() { S.SpiritOpen = !S.SpiritOpen; }
        /// Swap two bag stacks by position. The server validates both indices and echoes the new order.
        public void MoveItem(int from, int to)
        {
            if (from < 0 || to < 0 || from > ushort.MaxValue || to > ushort.MaxValue) return;
            _net.SendMoveItem((ushort)from, (ushort)to);
        }
        public void AdvanceJob() { if (S.JobInfo != null) _net.SendJobAdvance(S.JobInfo.Npc); }
        public void UiClick() { if (_sfx != null) _sfx.Play("click", 0.5f); }
        public void UiOpen() { if (_sfx != null) _sfx.Play("open", 0.5f); }
        public void UseBagSlot(int slot) { if (slot >= 0 && slot < S.Items.Count) _net.SendUseItem(S.Items[slot].Uid); }

        /// Quick use: the first usable consumable that restores hp (kind 0), fp (1) or energy (2) and is worth using now.
        float[] _autoNext = new float[3];

        /// The bag slot of the best potion for `kind` (0 hp, 1 fp, 2 energy): medium when a lot is missing, else small. -1 if none.
        int FindPotion(int kind, bool wantMedium)
        {
            int small = -1, medium = -1;
            for (int i = 0; i < S.Items.Count; i++)
            {
                var it = S.Items[i]; if (!it.Usable) continue;
                bool ok = kind == 0 ? it.Name.StartsWith("HP") : kind == 1 ? it.Name.StartsWith("FP") : it.Name.StartsWith("Energy");
                if (!ok) continue;
                if (it.Name.Contains("(M)")) { if (medium < 0) medium = i; } else if (small < 0) small = i;
            }
            return wantMedium && medium >= 0 ? medium : small >= 0 ? small : medium;
        }

        void LoadAuto()
        {
            for (int k = 0; k < 3; k++)
            {
                S.AutoOn[k] = PlayerPrefs.GetInt("auto_on" + k, 0) == 1;
                S.AutoPct[k] = Mathf.Clamp(PlayerPrefs.GetInt("auto_pct" + k, S.AutoPct[k]), 5, 95);
            }
            if (Environment.GetEnvironmentVariable("LEMURIAN_AUTOON") == "1") { for (int k = 0; k < 3; k++) { S.AutoOn[k] = true; S.AutoPct[k] = 95; } }   // dev: macro on for tests
        }

        public void SaveAuto()
        {
            for (int k = 0; k < 3; k++) { PlayerPrefs.SetInt("auto_on" + k, S.AutoOn[k] ? 1 : 0); PlayerPrefs.SetInt("auto_pct" + k, S.AutoPct[k]); }
            PlayerPrefs.Save();
        }

        /// How many potions of this kind are in the bags (for the macro panel).
        public int PotionCount(int kind)
        {
            int n = 0;
            foreach (var it in S.Items) if (it.Usable && (kind == 0 ? it.Name.StartsWith("HP") : kind == 1 ? it.Name.StartsWith("FP") : it.Name.StartsWith("Energy"))) n += (int)it.Count;
            return n;
        }

        void AutoPotions()
        {
            if (!S.Joined || S.Dead) return;
            float now = Time.time;
            var m = S.Me;
            float[] frac = { m.MaxHp == 0 ? 1f : (float)m.Hp / m.MaxHp, m.MaxFp == 0 ? 1f : (float)m.Resource / m.MaxFp, m.Energy / 100f };
            int[] missing = { (int)m.MaxHp - (int)m.Hp, (int)m.MaxFp - (int)m.Resource, 100 - m.Energy };
            int[] mediumAt = { 250, 70, 999 };
            for (int k = 0; k < 3; k++)
            {
                if (!S.AutoOn[k] || now < _autoNext[k] || frac[k] * 100f >= S.AutoPct[k]) continue;
                int slot = FindPotion(k, missing[k] >= mediumAt[k]);
                _autoNext[k] = now + 4.3f;   // the server enforces 4 s per kind; one try per window keeps the log quiet
                if (slot >= 0) _net.SendUseItem(S.Items[slot].Uid);
            }
        }

        public void QuickUse(int kind)
        {
            for (int i = 0; i < S.Items.Count; i++)
            {
                var it = S.Items[i]; if (!it.Usable) continue;
                bool hp = it.Name.StartsWith("HP"), fp = it.Name.StartsWith("FP"), en = it.Name.StartsWith("Energy");
                if ((kind == 0 && hp) || (kind == 1 && fp) || (kind == 2 && en)) { _net.SendUseItem(it.Uid); return; }
            }
            S.AddLog(kind == 0 ? "No HP potion in your bags." : kind == 1 ? "No FP potion in your bags." : "No energy tonic in your bags.", 4);
        }
        public void UnequipSlot(byte slot) { _net.SendUnequip(slot); }

        // ------------------------------------------------------------------ camera and world feel

        /// Development only: fills the trade window from the bag so a HUD capture can check the two panes without a
        /// second client. First two pieces your side, the third theirs; the server knows nothing of it.
        void DevTradeTable(string name)
        {
            S.Trading = true; S.TradeWith = 999999; S.TradeWithName = name;
            S.TradeMine.Clear(); S.TradeTheirs.Clear();
            for (int i = 0; i < S.Items.Count && i < 3; i++)
            {
                var it = S.Items[i];
                var line = new TradeLine { Uid = it.Uid, Id = it.Id, Count = it.Count, Grade = S.GradeAt(1, i) };
                if (i < 2) S.TradeMine.Add(line); else S.TradeTheirs.Add(line);
            }
            S.TradeMineKepeng = 250; S.TradeKepengText = "250"; S.TradeTheirsKepeng = 0;
            S.TradeMineOk = false; S.TradeTheirsOk = true;
            S.BagOpen[0] = true; S.ShowInventory = true;
        }

        /// The strongest jolt wins; overlapping blows do not stack into nausea.
        void ShakeCam(float amp) { if (amp > _shake) _shake = amp; }

        /// Ground colour for a boot's dust, kept dim: the motes are additive, so a bright tint would glow.
        static Color DustTint(Foot f)
        {
            // Additive motes over sunlit ground need more than the surface's own albedo to register at all; a
            // boot's dust in daylight is a pale scuff, not a dark smudge.
            switch (f)
            {
                case Foot.Sand: return new Color(0.72f, 0.65f, 0.50f);
                case Foot.Dirt: return new Color(0.58f, 0.47f, 0.33f);
                case Foot.Ash: return new Color(0.52f, 0.50f, 0.47f);
                default: return new Color(0.42f, 0.52f, 0.32f);
            }
        }

        /// An NPC speaks: the mouth follows the line for the server's `secs` (or a pace estimated from the text).
        /// When a TTS clip arrives, play it here and drive the same mouth with `SpeakLevel(rms)` from the audio.
        /// Nearest story NPC within `r` metres on the flat map (0 when none): the chat line becomes a question to it.
        uint NearestNpc(float r)
        {
            var me = MeEnt;
            if (me == null || me.T == null) return 0;
            uint best = 0;
            float bd = r * r;
            var p = me.T.position;
            foreach (var e in Ents.Values)
            {
                if (!e.IsNpc || e.Id < NpcBase || e.T == null) continue;
                float dx = e.T.position.x - p.x, dz = e.T.position.z - p.z, d = dx * dx + dz * dz;
                if (d < bd) { bd = d; best = e.Id; }
            }
            return best;
        }

        void SpeakNpc(uint id, string text, float secs, string voice)
        {
            if (string.IsNullOrEmpty(text)) return;
            float dur = secs > 0.05f ? secs : Mathf.Clamp(1.0f + text.Length * 0.055f, 1.2f, 14f);
            if (Ents.TryGetValue(id, out var e) && e.T != null)
            {
                var mouth = Mouth.Of(e.T.gameObject);
                if (mouth == null) return;
                // The line always goes in: it carries the vowels for the shapes and keeps the mouth busy when no
                // clip exists. A TTS clip, when the server names one, then replaces the energy with real audio.
                mouth.Say(text, dur);
                if (!string.IsNullOrEmpty(voice)) Voice.Play(mouth, voice);
            }
        }

        void UpdateCamera(float dt)
        {
            var me = MeEnt;
            if (me == null || me.T == null || Cam == null) return;
            var focus = me.T.position + Vector3.up * _focusY;
            if (!string.IsNullOrEmpty(_focusName) && !_focusLogged)
            {
                _focusLogged = true;
                var sb = new System.Text.StringBuilder();
                foreach (var kv in Ents) if (!string.IsNullOrEmpty(kv.Value.Name)) sb.Append(kv.Value.Name).Append('|');
                Debug.Log("FOCUS '" + _focusName + "' among: " + sb);
            }
            if (_camAt.HasValue) focus = new Vector3(_camAt.Value.x, Ground.Y(_camAt.Value.x, _camAt.Value.z) + _focusY, _camAt.Value.z);
            if (!string.IsNullOrEmpty(_focusName))
                foreach (var kv in Ents)
                {
                    var fe = kv.Value;
                    if (fe.T == null || fe.Id == S.MyId) continue;
                    if (fe.Name == _focusName || (fe.IsMob && MobName(fe.Kind) == _focusName)) { focus = fe.T.position + Vector3.up * 1.45f; break; }
                }
            var rot = Quaternion.Euler(_pitch, _yaw, 0f);
            var want = focus - rot * Vector3.forward * _dist;
            float floor = Ground.Y(want.x, want.z) + 1.0f;
            if (want.y < floor) want.y = floor;
            Cam.transform.position = Vector3.Lerp(Cam.transform.position, want, 1f - Mathf.Exp(-18f * dt));
            Cam.transform.rotation = Quaternion.LookRotation((focus - Cam.transform.position).normalized, Vector3.up);
            // A blow lands in the camera too: a short, decaying jolt across the view, never enough to lose the fight.
            _shake = Mathf.MoveTowards(_shake, 0f, dt * 2.4f);
            if (_shake > 0.0002f)
            {
                float t = Time.time * 34f;
                float ox = (Mathf.PerlinNoise(t, 0.37f) - 0.5f) * 2f, oy = (Mathf.PerlinNoise(0.61f, t) - 0.5f) * 2f;
                Cam.transform.position += Cam.transform.right * (ox * _shake) + Cam.transform.up * (oy * _shake * 0.7f);
            }
        }

        void UpdateWorldFeel()
        {
            var me = MeEnt;
            if (me == null || me.T == null) return;
            foreach (var lm in S.Landmarks)
                if (lm.Name.StartsWith("Portal") && Vector2.Distance(new Vector2(lm.X, lm.Y), new Vector2(me.T.position.x, me.T.position.z)) < 7f)
                    S.Prompt = "Walk into the portal:  " + lm.Name.Substring(8);
            var p = me.T.position;
            // Reactor hum rises near the Balai Reaktor.
            _sfx.SetHum(1f - Vector2.Distance(new Vector2(p.x, p.z), new Vector2(60, 32)) / 45f);
            // Zone banner on entering a landmark.
            if (Time.time >= _nextLandmark)
            {
                _nextLandmark = Time.time + 0.4f;
                int idx = -1;
                for (int i = 0; i < S.Landmarks.Count; i++)
                {
                    var l = S.Landmarks[i];
                    if (Vector2.Distance(new Vector2(l.X, l.Y), new Vector2(p.x, p.z)) < l.Radius) { idx = i; break; }
                }
                if (idx != S.LandmarkIndex)
                {
                    S.LandmarkIndex = idx;
                    if (idx >= 0) { S.Banner = S.Landmarks[idx].Name; S.BannerT = Time.time; }
                }
            }
            // Interaction prompt.
            S.Prompt = "";
            if (S.Dialogue == null && !S.Dead)
            {
                float bd = 6.5f;
                foreach (var kv in Ents)
                {
                    if (!kv.Value.IsNpc || kv.Value.T == null) continue;
                    float d = Vector3.Distance(kv.Value.T.position, p);
                    if (d < bd) { bd = d; S.Prompt = "[F]  Talk to " + kv.Value.Name; }
                }
                if (S.Prompt.Length == 0)
                    foreach (var n in S.Nodes)
                        if (Vector2.Distance(new Vector2(n.X, n.Y), new Vector2(p.x, p.z)) < 4.5f) S.Prompt = "[F]  Listen to the " + n.Name;
            }
        }

        // ------------------------------------------------------------------ helpers for the HUD

        public static string ClassName(int cls)
        {
            switch (cls)
            {
                case 1: return "Lattice Gunner"; case 2: return "Forgewright"; case 3: return "Aegis Warden";
                case 4: return "Emberblade"; case 5: return "Windrider"; case 6: return "Pyre-caller";
                default: return "Wanderer";
            }
        }

        /// The three base jobs are shared by both peoples; the specialist name only applies after the Level Up Job at 30.
        public static string BaseJobName(int cls)
        {
            switch (cls)
            {
                case 1: case 5: return "Bolt";
                case 2: case 6: return "Weave";
                case 3: case 4: return "Blade";
                default: return "Wanderer";
            }
        }

        // ------------------------------------------------------------------ accounts (HTTP, port 7778 on the game server)

        public void Auth(bool register, string email, string password)
        {
            if (S.AuthBusy) return;
            StartCoroutine(AuthRoutine(register, email, password));
        }

        IEnumerator AuthRoutine(bool register, string email, string password)
        {
            S.AuthBusy = true; S.AuthMsg = "...";
            string body = "{\"email\":" + Quote(email) + ",\"password\":" + Quote(password) + "}";
            using (var req = new UnityWebRequest("http://" + _host + ":7778/api/" + (register ? "register" : "login"), "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(body));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.timeout = 8;
                yield return req.SendWebRequest();
                object parsed = null;
                try { parsed = MiniJson.Parse(req.downloadHandler.text); } catch (Exception) { }
                var tok = MiniJson.Get(parsed, "token") as string; ulong t;
                if (req.result == UnityWebRequest.Result.Success && tok != null && ulong.TryParse(tok, out t) && t != 0)
                {
                    _net.Token = t; S.AccountEmail = (MiniJson.Get(parsed, "email") as string) ?? email;
                    PlayerPrefs.SetString("account_token", tok); PlayerPrefs.SetString("account_email", S.AccountEmail); PlayerPrefs.Save();
                    S.AuthMsg = register ? "Account created. You are signed in." : "Signed in.";
                }
                else
                {
                    var err = MiniJson.Get(parsed, "error") as string;
                    S.AuthMsg = err ?? "The server is not reachable yet. Wait a moment and try again.";
                }
            }
            S.AuthBusy = false;
        }

        public void SignOut()
        {
            PlayerPrefs.DeleteKey("account_token"); PlayerPrefs.DeleteKey("account_email"); PlayerPrefs.Save();
            S.AccountEmail = ""; S.AuthMsg = "Signed out. Playing as a guest on this device.";
            _net.Token = LoadToken();
        }

        static string Quote(string v)
        {
            var sb = new System.Text.StringBuilder("\"");
            foreach (var c in v ?? "") { if (c == '"' || c == '\\') sb.Append('\\'); if (c < 32) continue; sb.Append(c); }
            return sb.Append('"').ToString();
        }

        // ------------------------------------------------------------------ character flow

        public CreatorStage Stage;
        string _devScreen;   // dev: LEMURIAN_SCREEN="race" | "creator:<step>:<race>" jumps straight to a screen (for 3D screenshots)

        void DevScreen()
        {
            _devScreen = Environment.GetEnvironmentVariable("LEMURIAN_SCREEN");
            if (string.IsNullOrEmpty(_devScreen)) return;
            var p = _devScreen.Split(':');
            if (p[0] == "race") { GoRace(); return; }
            if (p[0] == "creator") { S.Race = p.Length > 2 ? int.Parse(p[2]) : 0; EnsureStage(); Stage.Theme(S.Race); BeginCreate(); var ea = Environment.GetEnvironmentVariable("LEMURIAN_APP"); if (!string.IsNullOrEmpty(ea)) { var q = ea.Split(','); for (int i = 0; i < 7 && i < q.Length; i++) { byte v; if (byte.TryParse(q[i], out v)) S.PickApp[i] = v; } } CreatorStep(p.Length > 1 ? int.Parse(p[1]) : 0); }
        }
        static readonly string[] RaceNames = { "Atlantean", "Garudhar" };

        void EnsureStage()
        {
            if (Stage == null && Cam != null) Stage = CreatorStage.Create(Cam);
        }

        public void GoTitle() { S.Scr = GameState.Screen.Title; EnsureStage(); Stage.Theme(0); Stage.SetPeopleView(); ShowPeople(); }

        public void GoRace() { S.Scr = GameState.Screen.Race; EnsureStage(); Stage.SetPeopleView(); ShowPeople(); }

        void ShowPeople()
        {
            Stage.SetHero(0, 3, DefaultApp(0), true);
            Stage.SetHero(1, 4, DefaultApp(1), true);
        }

        public static byte[] DefaultApp(int race)
        {
            // gender, skin, hair colour, eye colour, height, build, hair style
            return race == 0 ? new byte[] { 0, 4, 1, 6, 3, 3, 1 } : new byte[] { 0, 4, 5, 3, 3, 3, 1 };
        }

        /// People chosen: ask the server whether this account already has a character.
        public void PickRace(int race)
        {
            S.Race = race; S.Scr = GameState.Screen.Check; S.ExistsKnown = false; S.Exists = false; S.CheckMsg = ""; S.ConfirmDelete = false;
            EnsureStage(); Stage.Theme(race); Stage.SetSingleView(false);
            Stage.ClearHero(1);
            Stage.SetHero(0, race == 0 ? 3 : 4, DefaultApp(race), true);
            if (!S.Checking) StartCoroutine(CheckRoutine());
        }

        IEnumerator CheckRoutine()
        {
            S.Checking = true; S.CheckMsg = "Looking for your character...";
            for (int attempt = 0; attempt < 25; attempt++)
            {
                using (var req = Post("character", "{\"token\":\"" + _net.Token + "\"}"))
                {
                    yield return req.SendWebRequest();
                    object j = null; try { j = MiniJson.Parse(req.downloadHandler.text); } catch (Exception) { }
                    if (req.result == UnityWebRequest.Result.Success && j != null)
                    {
                        bool exists = MiniJson.Get(j, "exists") is bool b && b;
                        S.Exists = exists; S.ExistsKnown = true;
                        if (exists)
                        {
                            S.ExistsClass = (ushort)MiniJson.Int(MiniJson.Get(j, "class")); S.ExistsLevel = MiniJson.Int(MiniJson.Get(j, "level"));
                            var arr = MiniJson.Arr(MiniJson.Get(j, "app")); var a = new byte[7];
                            if (arr != null) for (int i = 0; i < 7 && i < arr.Count; i++) a[i] = (byte)MiniJson.Int(arr[i]);
                            S.ExistsApp = a;
                            S.Race = S.ExistsClass >= 4 ? 1 : 0;
                            Stage.Theme(S.Race);
                            Stage.SetHero(0, S.ExistsClass, a, true);
                            S.Checking = false; S.CheckMsg = ""; yield break;
                        }
                        S.Checking = false; S.CheckMsg = "";
                        BeginCreate(); yield break;
                    }
                }
                S.CheckMsg = attempt < 4 ? "Waking the server..." : "Still waiting for the server...";
                yield return new WaitForSeconds(0.8f);
            }
            S.Checking = false; S.CheckMsg = "Cannot reach the server. Is it built?  cd server && cargo build --release";
        }

        UnityWebRequest Post(string path, string json)
        {
            var req = new UnityWebRequest("http://" + _host + ":7778/api/" + path, "POST");
            req.uploadHandler = new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(json));
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.timeout = 5;
            return req;
        }

        public void DeleteCharacter() { StartCoroutine(DeleteRoutine()); }

        IEnumerator DeleteRoutine()
        {
            using (var req = Post("character/delete", "{\"token\":\"" + _net.Token + "\"}"))
            {
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success) { S.ConfirmDelete = false; S.ExistsKnown = true; S.Exists = false; BeginCreate(); }
                else S.CheckMsg = "Could not delete: the server did not answer.";
            }
        }

        void BeginCreate()
        {
            S.Scr = GameState.Screen.Creator; S.Step = 0;
            Stage.ClearHero(1);
            S.PickClass = (ushort)(S.Race * 3 + 1);
            S.PickApp = DefaultApp(S.Race);
            RefreshPreview();
            Stage.SetSingleView(false);
        }

        public void RefreshPreview()
        {
            if (Stage == null) return;
            Stage.SetHero(0, S.PickClass, S.PickApp, S.Step == 0 || S.Step == 3, S.Step == 2);
        }

        public void CreatorStep(int step)
        {
            S.Step = Mathf.Clamp(step, 0, 3);
            Stage.SetSingleView(S.Step == 2);
            RefreshPreview();
        }

        public void CreateCharacter()
        {
            _net.App = (byte[])S.PickApp.Clone(); S.IntroPage = 0; S.IntroStart = Time.time; S.Scr = GameState.Screen.Intro;
            Stage.SetCombat(0, true); Stage.SetSingleView(false);
        }

        public void IntroNext()
        {
            if (S.IntroPage >= 2) { EnterNew(); return; }
            S.IntroPage++; S.IntroStart = Time.time;
        }

        public void EnterNew() { EnterWorld(S.PickClass, S.PickApp); }
        public void EnterExisting() { EnterWorld(S.ExistsClass, S.ExistsApp); }

        void EnterWorld(ushort cls, byte[] app)
        {
            _net.App = (byte[])app.Clone();
            S.ChosenClass = cls; S.Scr = GameState.Screen.Play; _startT = Time.time;
            if (Stage != null) { Destroy(Stage.gameObject); Stage = null; }
            if (Cam != null) { Cam.clearFlags = CameraClearFlags.SolidColor; Cam.backgroundColor = new Color(0.62f, 0.78f, 0.82f); Cam.fieldOfView = 52f; }
        }

        public void ChooseClass(ushort cls) { S.ChosenClass = cls; _startT = Time.time; }
        public void Choose(ushort quest, byte choice) { _net.SendChoose(quest, choice); S.Dialogue = null; }

        public string MobName(ushort kind) { MobKindInfo i; return S.MobKinds.TryGetValue(kind, out i) ? i.Name : "Unknown"; }
        public bool MobIsBoss(ushort kind) { MobKindInfo i; return S.MobKinds.TryGetValue(kind, out i) && i.Boss; }
        public string NpcTitle(uint id) { foreach (var n in S.Npcs) if (n.Id == id) return n.Title; return ""; }
    }
}
