using UnityEngine;

namespace Lemurian
{
    /// The 3D stage behind the title, people, creator and story screens: a lit platform far above the game world, heroes standing on it,
    /// and the camera framing them. The creator rebuilds the hero whenever a choice changes.
    public sealed class CreatorStage : MonoBehaviour
    {
        public static readonly Vector3 Origin = new Vector3(0f, 1500f, 0f);

        Camera _cam; Transform _root;
        readonly GameObject[] _heroes = new GameObject[2];
        readonly Transform[] _slots = new Transform[2];
        Light _key, _rim, _fill;
        Material _floorMat, _glowMat;
        Vector3 _camPos, _look; float _fov = 40f;
        public float HeroYaw;                    // drag-rotation of the single creator hero
        public int Hover = -1;                   // race screen: which hero is highlighted
        float _t;

        public static CreatorStage Create(Camera cam)
        {
            var g = new GameObject("CreatorStage");
            g.transform.position = Origin;
            var s = g.AddComponent<CreatorStage>();
            s.Build(cam);
            return s;
        }

        void Build(Camera cam)
        {
            _cam = cam; _root = transform;
            _glowMat = Art.Mat(new Color(0.4f, 0.9f, 1f), 1.8f, 0.8f);
            var floor = Art.Mat(new Color(0.10f, 0.12f, 0.15f), 0f, 0.55f);
            // Platform: a low drum with a glowing rim and engraved rings.
            Armor.Mk(_root, MeshKit.Lathe(new[] { new Vector2(0.001f, -0.3f), new Vector2(3.6f, -0.3f), new Vector2(3.7f, -0.12f), new Vector2(3.55f, 0f), new Vector2(0.001f, 0f) }, 48, 1f, "Platform"), floor, Vector3.zero);
            Armor.Mk(_root, MeshKit.Torus(3.45f, 0.035f, 64, 6), _glowMat, new Vector3(0, 0.01f, 0));
            Armor.Mk(_root, MeshKit.Torus(2.2f, 0.02f, 64, 6), _glowMat, new Vector3(0, 0.01f, 0));
            // Slow rings behind the heroes.
            for (int i = 0; i < 3; i++)
            {
                var ring = Armor.Mk(_root, MeshKit.Torus(4.5f + i * 1.1f, 0.03f, 72, 6), _glowMat, new Vector3(0, 2.2f, -4.5f), new Vector3(90f, 0, 0));
                ring.AddComponent<Ambient>().Spin = (i % 2 == 0 ? 8f : -6f) - 0f;
                ring.transform.localRotation = Quaternion.Euler(80f + i * 6f, 0, 0);
            }
            // Motes drifting in the air.
            var rng = new System.Random(4);
            for (int i = 0; i < 40; i++)
            {
                var m = Art.Ball(_root, new Vector3((float)rng.NextDouble() * 12f - 6f, (float)rng.NextDouble() * 4.5f, (float)rng.NextDouble() * -6f - 0.5f), Vector3.one * (0.03f + (float)rng.NextDouble() * 0.05f), _glowMat);
                var a = m.AddComponent<Ambient>(); a.BobAmp = 0.15f; a.BobSpeed = 0.5f + (float)rng.NextDouble();
            }
            _key = Light("Key", new Vector3(-2.5f, 3.5f, 3.5f), new Color(1f, 0.93f, 0.82f), 2.4f, 14f);
            _rim = Light("Rim", new Vector3(2.8f, 2.6f, -2.5f), new Color(0.3f, 0.9f, 1f), 3.2f, 12f);
            _fill = Light("Fill", new Vector3(0f, 1f, 4.5f), new Color(0.5f, 0.55f, 0.7f), 0.9f, 10f);
            _slots[0] = new GameObject("SlotA").transform; _slots[0].SetParent(_root, false);
            _slots[1] = new GameObject("SlotB").transform; _slots[1].SetParent(_root, false);
            // Cameras: the world uses its own clear flags, restored when the stage is destroyed.
            _cam.clearFlags = CameraClearFlags.SolidColor;
            Theme(0);
            SetPeopleView();
        }

        Light Light(string n, Vector3 pos, Color c, float intensity, float range)
        {
            var g = new GameObject(n); g.transform.SetParent(_root, false); g.transform.localPosition = pos;
            var l = g.AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.intensity = intensity; l.range = range; l.shadows = LightShadows.None;
            return l;
        }

        /// 0 Atlantean (teal and gold), 1 Garudhar (ember and iron).
        public void Theme(int race)
        {
            bool a = race == 0;
            _cam.backgroundColor = a ? new Color(0.02f, 0.07f, 0.10f) : new Color(0.09f, 0.04f, 0.03f);
            var c = a ? new Color(0.3f, 0.9f, 1f) : new Color(1f, 0.5f, 0.18f);
            if (_rim != null) _rim.color = c;
            _glowMat.SetColor("_BaseColor", c);
            if (_glowMat.HasProperty("_EmissionColor")) _glowMat.SetColor("_EmissionColor", c * 2.2f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = a ? new Color(0.10f, 0.18f, 0.22f) : new Color(0.20f, 0.12f, 0.10f);
            RenderSettings.fog = false;
            HeightFog.SetEnabled(false);
        }

        // ------------------------------------------------------------------ heroes

        public static byte[] KitLook(int cls)
        {
            int fam = cls >= 4 ? 0 : 1;                 // first (Lv 1-5) family of each people: Kutai 0, Tarumanagara 1
            int wt = StarterWeapon(cls); byte f = (byte)((fam + 1) << 4);
            return new byte[] { f, f, f, f, f, (byte)(f | wt), (byte)(wt == 0 ? f : 0) };
        }
        public static int StarterWeapon(int cls) { switch (cls) { case 1: return 3; case 2: return 4; case 3: return 0; case 4: return 1; case 5: return 2; default: return 5; } }

        public void SetHero(int slot, int cls, byte[] app, bool combat, bool bareHead = false)
        {
            if (_heroes[slot] != null) Destroy(_heroes[slot]);
            var look = KitLook(cls); if (bareHead) look[0] = 0;
            var go = Actors.Player(false, (byte)cls, look, app);
            go.transform.SetParent(_slots[slot], false);
            go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity;
            var anim = go.GetComponent<ActorAnim>(); if (anim != null) anim.SetCombat(combat);
            _heroes[slot] = go;
        }

        public void ClearHero(int slot) { if (_heroes[slot] != null) Destroy(_heroes[slot]); _heroes[slot] = null; }
        public void SetCombat(int slot, bool on) { if (_heroes[slot] != null) { var a = _heroes[slot].GetComponent<ActorAnim>(); if (a != null) a.SetCombat(on); } }

        // ------------------------------------------------------------------ camera views

        /// Two heroes side by side: title and the choice of people.
        public void SetPeopleView()
        {
            // the camera looks toward -z, so +x is on the left of the screen: the Atlantean (slot 0) stands on the left
            _slots[0].localPosition = new Vector3(1.25f, 0, 0); _slots[0].localRotation = Quaternion.Euler(0, -12f, 0);
            _slots[1].localPosition = new Vector3(-1.25f, 0, 0); _slots[1].localRotation = Quaternion.Euler(0, 12f, 0);
            _camPos = Origin + new Vector3(0, 1.35f, 4.3f); _look = Origin + new Vector3(0, 1.0f, 0); _fov = 40f;
        }

        /// One hero on the left of the screen (the creator panel takes the right); `face` zooms to the head.
        public void SetSingleView(bool face)
        {
            _slots[0].localPosition = Vector3.zero;
            _camPos = Origin + (face ? new Vector3(-0.55f, 1.64f, 1.7f) : new Vector3(-0.8f, 1.15f, 3.1f));
            _look = Origin + (face ? new Vector3(-0.55f, 1.58f, 0) : new Vector3(-0.8f, 0.95f, 0));
            _fov = face ? 32f : 38f;
        }

        public void SetHoverHero(int h) { Hover = h; }
        public void Turn(float deg) { HeroYaw += deg; }

        void Update()
        {
            _t += Time.deltaTime;
            if (_cam == null) return;
            _cam.transform.position = Vector3.Lerp(_cam.transform.position, _camPos, 1f - Mathf.Exp(-5f * Time.deltaTime));
            var want = Quaternion.LookRotation((_look - _cam.transform.position).normalized, Vector3.up);
            _cam.transform.rotation = Quaternion.Slerp(_cam.transform.rotation, want, 1f - Mathf.Exp(-6f * Time.deltaTime));
            _cam.fieldOfView = Mathf.Lerp(_cam.fieldOfView, _fov, 1f - Mathf.Exp(-5f * Time.deltaTime));
            // Heroes: a gentle sway for the single hero, a brighter one under the cursor on the people screen.
            if (_slots[0].localPosition.x == 0f && _heroes[0] != null) _heroes[0].transform.localRotation = Quaternion.Euler(0, HeroYaw + Mathf.Sin(_t * 0.6f) * 4f, 0);
            else
            {
                if (_heroes[0] != null) _heroes[0].transform.localScale = Vector3.Lerp(_heroes[0].transform.localScale, Vector3.one * (Hover == 0 ? 1.05f : 1f), 0.15f);
                if (_heroes[1] != null) _heroes[1].transform.localScale = Vector3.Lerp(_heroes[1].transform.localScale, Vector3.one * (Hover == 1 ? 1.05f : 1f), 0.15f);
            }
        }

        void OnDestroy() { RenderSettings.fog = true; HeightFog.SetEnabled(true); }
    }
}
