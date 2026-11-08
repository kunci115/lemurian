using System.Collections.Generic;
using UnityEngine;

namespace Lemurian
{
    /// Where a stowed weapon hangs when it is put away: across the back or at the hip.
    public enum SheathKind { None, Back, Hip }

    /// One hand's grip on a weapon, as weights over the finger joints: the knuckle/tip column, the index and
    /// the thumb. A gun keeps the index straight; a bow hand stays nearly open; a hilt closes all of them.
    public struct HandGrip
    {
        public float Fist, Index, Thumb;
        public HandGrip(float fist, float index, float thumb) { Fist = fist; Index = index; Thumb = thumb; }
    }

    /// Everything the code needs to know about one weapon class, in one place: how it rests in the body frame,
    /// how many hands it needs, how it hooks onto a hand socket, how it stows, how the fingers wrap it. This is
    /// the single source of truth that used to be a scatter of `wtype` switches across four files.
    public sealed class WeaponProfile
    {
        public int Type;
        public bool TwoHanded;                 // both hands hold the weapon (the off hand is solved onto Grip2)
        public bool PrimaryL;                  // held in the left hand (bow); every other class hangs from the right
        public SheathKind Sheath = SheathKind.Back;
        public Vector3 RestPos, RestEuler;     // body-frame carry when the weapon is drawn (rig-mounted bodies)
        public Vector3 SocketEuler;            // cant added on the hand socket
        public Vector3 Grip2;                  // off-hand anchor in the weapon's own frame
        public Vector3 SheathPos, SheathEuler; // body-frame stow pose (rig-mounted bodies)
        public float TrailWidth = 0.16f;
        public float SheathScale = 1f;
        public HandGrip GripR, GripL;          // finger wrap per hand; GripL unused on one-hand weapons
        public string AttackClip = "attack_light";
    }

    /// Weapon models by type (0 knife, 1 sword, 2 bow, 3 gun, 4 mace, 5 staff, 6 spear, 7 special) in the hand anchor.
    /// The family sets the tier: families 0-1 are the plain starter weapons (wood, bronze, bark), 2+ use the alloy-and-glow look of ArmorTech.
    /// Peoples: odd families are Atlantean crystal tech, even families Garudhar forged ember metal.
    /// A two-handed weapon mounted on the character frame (not on a hand): both hands are solved onto its grips.
    public sealed class WeaponRig
    {
        public Transform Root;          // child of the visual root, posed in front of the chest
        public Transform Weapon;        // the "Weapon" object inside Root (also carries StanceItem)
        public Transform GripR, GripL;  // where the right and the left hand go
        public Transform Tip, Muzzle;   // effect anchors (blade tip trail, gun muzzle, staff gem)
        public Transform Arrow;         // the nocked arrow on a bow, shown only while the string is drawn
        public int WType; public bool Atlantean;
        public Vector3 BasePos; public Vector3 BaseEuler;
        public Vector3 SheathPos; public Vector3 SheathEuler;
        public Vector3 GripRBase;
        public TrailRenderer Trail;
        public Transform ShieldRoot;     // knife + shield: the shield held in front of the chest (its grip is GripL)
    }

    public static class WeaponKit
    {
        static Transform Anchor(Transform parent, string name, Vector3 local)
        {
            var g = new GameObject(name).transform; g.SetParent(parent, false); g.localPosition = local; return g;
        }

        /// Euler angles that point the weapon's shaft (+y) along `dir` in the character frame.
        static Vector3 Along(Vector3 dir) { return Quaternion.FromToRotation(Vector3.up, dir.normalized).eulerAngles; }

        static readonly HandGrip Hilt = new HandGrip(0.85f, 0.85f, 0.5f);      // closed around a hilt
        static readonly HandGrip Shaft = new HandGrip(0.8f, 0.7f, 0.45f);       // wrapped on a haft
        static readonly HandGrip Open = new HandGrip(0.25f, 0.1f, 0.15f);       // bow hand at rest

        public static readonly WeaponProfile[] Profiles = BuildProfiles();
        public static WeaponProfile Profile(int wtype) { return Profiles[Mathf.Clamp(wtype, 0, 7)]; }

        static WeaponProfile[] BuildProfiles()
        {
            var p = new WeaponProfile[8];
            // knife: held forward and low, blade out; stows at the left hip
            p[0] = new WeaponProfile
            {
                Type = 0, TwoHanded = false, Sheath = SheathKind.Hip,
                RestPos = new Vector3(0.19f, 1.04f, 0.30f), RestEuler = new Vector3(64f, 0f, -8f),
                SheathPos = new Vector3(-0.17f, 0.02f, 0.06f), SheathEuler = new Vector3(155f, 20f, -18f),
                GripR = Hilt, GripL = Open, AttackClip = "attack_stab",
            };
            // sword: carried in the right hand at the side, point down and back (owner: "dijinjing"); over the back when stowed
            p[1] = new WeaponProfile
            {
                Type = 1, TwoHanded = false, Sheath = SheathKind.Back,
                RestPos = new Vector3(0.26f, 0.84f, -0.04f), RestEuler = Along(new Vector3(0.12f, -0.72f, -0.68f)),
                Grip2 = new Vector3(0f, -0.24f, 0f),
                SheathPos = new Vector3(0.02f, 0.12f, -0.17f), SheathEuler = new Vector3(20f, 0f, 40f),
                TrailWidth = 0.16f, GripR = Hilt, GripL = Open, AttackClip = "attack_heavy",
            };
            // bow: held out in the left hand; the drawing hand goes to the nock
            p[2] = new WeaponProfile
            {
                Type = 2, TwoHanded = true, PrimaryL = true, Sheath = SheathKind.Back,
                RestPos = new Vector3(-0.20f, 1.24f, 0.44f), RestEuler = new Vector3(0f, 0f, 25f),
                Grip2 = new Vector3(0f, 0f, -0.45f),
                SheathPos = new Vector3(0.02f, 0.05f, -0.20f), SheathEuler = new Vector3(0f, 0f, 65f),
                GripR = new HandGrip(0.5f, 0.35f, 0.3f), GripL = Open, AttackClip = "attack_shoot",
            };
            // gun: at the shoulder, aimed forward; index stays on the trigger
            p[3] = new WeaponProfile
            {
                Type = 3, TwoHanded = true, Sheath = SheathKind.Back,
                RestPos = new Vector3(0.11f, 1.26f, 0.14f), RestEuler = new Vector3(0f, -7f, 0f),
                Grip2 = new Vector3(0f, -0.03f, 0.2f),
                SheathPos = new Vector3(0f, 0.10f, -0.20f), SheathEuler = new Vector3(0f, 0f, -55f),
                GripR = new HandGrip(0.8f, 0.05f, 0.3f), GripL = new HandGrip(0.6f, 0.5f, 0.35f), AttackClip = "attack_shoot",
            };
            // mace: port-arms carry, head up over the left shoulder, right hand low, left hand higher
            p[4] = new WeaponProfile
            {
                Type = 4, TwoHanded = true, Sheath = SheathKind.Back,
                RestPos = new Vector3(0.12f, 1.02f, 0.28f), RestEuler = Along(new Vector3(-0.62f, 0.75f, 0.20f)),
                Grip2 = new Vector3(0f, 0.35f, 0f),
                SheathPos = new Vector3(0f, 0.06f, -0.22f), SheathEuler = new Vector3(0f, 0f, 30f),
                TrailWidth = 0.2f, GripR = Shaft, GripL = Shaft, AttackClip = "attack_heavy",
            };
            // staff: diagonal across the body, hands wide (right low, left high)
            p[5] = new WeaponProfile
            {
                Type = 5, TwoHanded = true, Sheath = SheathKind.Back,
                RestPos = new Vector3(0.20f, 0.90f, 0.20f), RestEuler = Along(new Vector3(-0.70f, 0.62f, 0.35f)),
                Grip2 = new Vector3(0f, 0.66f, 0f),
                SheathPos = new Vector3(0f, 0f, -0.20f), SheathEuler = new Vector3(0f, 0f, 30f),
                GripR = new HandGrip(0.8f, 0.7f, 0.45f), GripL = new HandGrip(0.55f, 0.5f, 0.4f), AttackClip = "attack_thrust",
            };
            // spear: rear hand at the right hip, point forward and up past the left shoulder
            p[6] = new WeaponProfile
            {
                Type = 6, TwoHanded = true, Sheath = SheathKind.Back,
                RestPos = new Vector3(0.12f, 1.05f, 0.06f), RestEuler = Along(new Vector3(-0.60f, 0.30f, 0.74f)),
                Grip2 = new Vector3(0f, 0.45f, 0f),
                SheathPos = new Vector3(0f, 0f, -0.22f), SheathEuler = new Vector3(0f, 0f, 20f),
                TrailWidth = 0.2f, GripR = Shaft, GripL = Shaft, AttackClip = "attack_thrust",
            };
            // special: the cakra pair / war fan keeps the staff carry and a short blade trail
            p[7] = new WeaponProfile
            {
                Type = 7, TwoHanded = true, Sheath = SheathKind.Back,
                RestPos = new Vector3(0.12f, 1.12f, 0.30f), RestEuler = Along(new Vector3(-0.55f, 0.80f, 0.24f)),
                Grip2 = new Vector3(-0.12f, -0.02f, 0.04f),
                SheathPos = new Vector3(0f, 0f, -0.20f), SheathEuler = new Vector3(0f, 0f, 30f),
                TrailWidth = 0.16f, GripR = Hilt, GripL = Hilt, AttackClip = "attack_heavy",
            };
            return p;
        }

        /// Rest pose of a weapon in the character frame (x right, y up, z forward) and which hand holds the weapon's origin.
        public static void RestPose(int wtype, out Vector3 pos, out Vector3 euler)
        {
            var p = Profile(wtype);
            pos = p.RestPos; euler = p.RestEuler;
        }

        /// Grip mode for the two-hand solver: 0 hilt at the chest, 1 mixed shaft carry, 2 hanging carry.
        public static int GripMode(int wtype)
        {
            return wtype == 4 || wtype == 5 || wtype == 6 || wtype == 7 ? 1 : wtype == 1 ? 2 : 0;
        }

        /// Sockets are named anchors under the real bones. Every weapon, shield or prop parents to one, so an
        /// attachment never depends on code repeating an offset. Reuses an existing child, so a body can be
        /// rebuilt without stacking sockets.
        public static Transform OpenSocket(Transform bone, string name, Vector3 pos, Vector3 euler, float scale)
        {
            if (bone == null) return null;
            var t = bone.Find(name);
            if (t == null) { t = new GameObject(name).transform; t.SetParent(bone, false); }
            t.localPosition = pos;
            t.localRotation = Quaternion.Euler(euler);
            t.localScale = Vector3.one * Mathf.Max(0.01f, scale);
            return t;
        }

        /// Body-height factor for socket and weapon size: our bodies are procedurally sized, so a taller body
        /// gets a slightly bigger weapon, within a sane band.
        public static float BodyScale(float height) { return Mathf.Clamp(height / 1.7f, 0.85f, 1.15f); }

        /// The stow socket for a profile: across the back (under the torso pivot) or at the hip (under the pelvis).
        public static Transform SheathSocket(WeaponProfile p, Transform torso, Transform pelvis)
        {
            if (p == null || p.Sheath == SheathKind.None) return null;
            bool hip = p.Sheath == SheathKind.Hip;
            var bone = hip ? pelvis : torso;
            if (bone == null) return null;
            return OpenSocket(bone, hip ? "Socket_Sheath_Hip" : "Socket_Sheath_Back", p.SheathPos, p.SheathEuler, p.SheathScale);
        }

        /// Knife + shield: the shield is held in front of the chest on its own mount; the left hand goes to its grip.
        public static void AddShield(WeaponRig rig, Transform vis, int fam)
        {
            var sr = new GameObject("ShieldRig").transform; sr.SetParent(vis, false);
            sr.gameObject.AddComponent<StanceItem>();
            Armor.Shield(sr, fam);
            var inner = sr.Find("Shield"); if (inner != null) inner.localPosition = Vector3.zero;
            sr.localPosition = new Vector3(-0.21f, 1.16f, 0.30f); sr.localRotation = Quaternion.Euler(0f, 100f, 0f);
            rig.ShieldRoot = sr; rig.GripL = sr;
        }

        /// Soft energy aura around the blade / head / stone of advanced weapons (set 2 and up).
        static void Aura(Transform hand, int wtype, int fam, Color col)
        {
            if (fam < 2) return;
            float amp = Mathf.Min(0.32f + fam / 2 * 0.035f, 0.62f);   // the aura thickens set by set
            var gm = Art.Ghost(new Color(col.r, col.g, col.b, amp));
            var gm2 = Art.Ghost(new Color(1f, 1f, 1f, amp * 0.5f));
            switch (wtype)
            {
                case 0: { var a = Mk(hand, MeshKit.TaperedCapsule(0.05f, 0.012f, 0.56f, 8, 2), gm, new Vector3(0, 0.43f, 0)); a.AddComponent<Ambient>().PulseAmp = 0.1f; break; }
                case 1: { var a = Mk(hand, MeshKit.TaperedCapsule(0.075f, 0.014f, 1.0f, 8, 2), gm, new Vector3(0, 1.08f, 0)); a.AddComponent<Ambient>().PulseAmp = 0.08f; Mk(hand, MeshKit.TaperedCapsule(0.035f, 0.008f, 0.9f, 8, 2), gm2, new Vector3(0, 1.02f, 0)); break; }
                case 4: { var a = Art.Ball(hand, new Vector3(0, 0.66f, 0), Vector3.one * 0.3f, gm); a.AddComponent<Ambient>().PulseAmp = 0.12f; break; }
                case 6: { var a = Mk(hand, MeshKit.TaperedCapsule(0.09f, 0.012f, 1.1f, 8, 2), gm, new Vector3(0, 1.62f, 0)); a.AddComponent<Ambient>().PulseAmp = 0.09f; Mk(hand, MeshKit.TaperedCapsule(0.04f, 0.008f, 0.8f, 8, 2), gm2, new Vector3(0, 1.5f, 0)); break; }
                case 5: { var a = Art.Ball(hand, new Vector3(0, 1.12f, 0), Vector3.one * 0.26f, gm); var am = a.AddComponent<Ambient>(); am.PulseAmp = 0.14f; am.BobAmp = 0.02f; break; }
                case 7: { var a = Art.Ball(hand, new Vector3(0f, 0.05f, 0.12f), Vector3.one * 0.24f, gm); a.AddComponent<Ambient>().PulseAmp = 0.12f; break; }
            }
        }

        /// Builds the carried weapon on the visual root for VRM bodies: it hangs in the character frame
        /// and both hands are solved onto its grips.
        public static WeaponRig BuildRig(Transform vis, int wtype, int fam)
        {
            var p = Profile(wtype);
            var rig = new WeaponRig { WType = wtype, Atlantean = Atl(fam) };
            rig.Root = new GameObject("WeaponRig").transform; rig.Root.SetParent(vis, false);
            RestPose(wtype, out rig.BasePos, out rig.BaseEuler);
            rig.SheathPos = p.SheathPos; rig.SheathEuler = p.SheathEuler;
            rig.Root.localPosition = rig.BasePos; rig.Root.localRotation = Quaternion.Euler(rig.BaseEuler);
            rig.Weapon = Visual(wtype, fam, true);
            rig.Weapon.SetParent(rig.Root, false);
            rig.Weapon.localPosition = Vector3.zero; rig.Weapon.localRotation = Quaternion.identity; rig.Weapon.localScale = Vector3.one;
            rig.Weapon.gameObject.SetActive(true);
            rig.Weapon.gameObject.AddComponent<StanceItem>().Rig = true;
            var w = rig.Weapon;
            rig.Arrow = w.Find("Grip2/Arrow") ?? w.Find("Arrow");   // the nocked arrow hangs under the string anchor
            var g2 = w.Find("Grip2");
            if (wtype == 2) { rig.GripL = w; rig.GripR = g2; }                    // bow: left hand on the grip, right hand draws the string
            else if (p.TwoHanded) { rig.GripR = w; rig.GripL = g2; }              // both hands on the weapon
            else { rig.GripR = w; rig.GripL = null; }                             // knife and sword: one hand, the other arm swings free
            rig.GripRBase = rig.GripR.localPosition;
            rig.Tip = w.Find("Tip"); rig.Muzzle = w.Find("Muzzle");
            rig.Trail = rig.Tip != null ? rig.Tip.GetComponent<TrailRenderer>() : null;
            return rig;
        }

        static bool Atl(int fam) { return (fam & 1) == 1; }
        static GameObject Mk(Transform p, Mesh m, Material mat, Vector3 pos, Vector3 euler = default) { return Armor.Mk(p, m, mat, pos, euler, 1f); }
        static Mesh Box(float x, float y, float z, float r = 0.015f) { return MeshKit.RoundedBox(new Vector3(x, y, z), r, 3, 0.5f); }
        static Mesh Rod(float r, float len) { return MeshKit.Lathe(new[] { new Vector2(r, 0f), new Vector2(r, len) }, 10, 1f, "Rod"); }
        static Mesh Gem(float r, float h) { return MeshKit.Lathe(new[] { new Vector2(0.001f, -h), new Vector2(r, -h * 0.25f), new Vector2(r * 0.9f, h * 0.25f), new Vector2(0.001f, h) }, 6, 1f, "Gem"); }

        static void Grip2(Transform hand, Vector3 local)
        {
            var g = new GameObject("Grip2").transform; g.SetParent(hand, false); g.localPosition = local;
        }

        // Built weapon visuals, one prototype per (class, family, fx) and clones of it thereafter. A family's
        // meshes, materials and anchors are identical on every body, so building them once saves the whole
        // mesh construction on every spawn and join.
        static readonly Dictionary<int, GameObject> Protos = new Dictionary<int, GameObject>();
        static GameObject _holder;

        /// A fresh weapon visual (the "Weapon" object and its children) cloned from the cached prototype.
        static Transform Visual(int wtype, int fam, bool fx)
        {
            int key = (wtype << 9) | ((fam & 255) << 1) | (fx ? 1 : 0);
            if (!Protos.TryGetValue(key, out var proto))
            {
                if (_holder == null) { _holder = new GameObject("WeaponProtos"); _holder.hideFlags = HideFlags.HideAndDontSave; Object.DontDestroyOnLoad(_holder); }
                var protoT = new GameObject("Weapon").transform;
                protoT.SetParent(_holder.transform, false);
                Fill(protoT, wtype, fam);
                if (fx)
                {
                    Aura(protoT, wtype, fam, Atl(fam) ? new Color(0.3f, 0.95f, 1f) : new Color(1f, 0.55f, 0.15f));
                    var tip = protoT.Find("Tip");
                    if (tip != null && (wtype == 1 || wtype == 4 || wtype == 6 || wtype == 7))
                    {
                        var tr = tip.gameObject.AddComponent<TrailRenderer>();
                        tr.time = 0.22f; tr.startWidth = Profile(wtype).TrailWidth; tr.endWidth = 0f; tr.minVertexDistance = 0.02f; tr.emitting = false;
                        var shader = Shader.Find("Sprites/Default");
                        if (shader != null) tr.material = new Material(shader);
                        var col = Atl(fam) ? new Color(0.35f, 0.95f, 1f) : new Color(1f, 0.55f, 0.2f);
                        var gr = new Gradient(); gr.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(col, 0.4f), new GradientColorKey(col, 1f) }, new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
                        tr.colorGradient = gr;
                    }
                }
                proto = protoT.gameObject;
                proto.SetActive(false);
                Protos[key] = proto;
            }
            var inst = Object.Instantiate(proto);
            inst.name = "Weapon";
            return inst.transform;
        }

        /// A weapon in a hand socket (procedural bodies and anything that carries the weapon on the hand).
        /// Returns true when the weapon needs both hands.
        public static bool Build(Transform socket, int wtype, int fam)
        {
            var p = Profile(wtype);
            var w = Visual(wtype, fam, false);
            w.SetParent(socket, false);
            w.localPosition = Vector3.zero;
            w.localRotation = Quaternion.identity;   // the socket carries the per-class cant
            w.localScale = Vector3.one;
            w.gameObject.SetActive(true);
            w.gameObject.AddComponent<StanceItem>();
            return p.TwoHanded;
        }

        /// The stowed copy of a hand weapon: the same visual under the sheath socket, hidden until the weapon
        /// is put away. Returns the stow socket, or null when the profile has nowhere to stow.
        public static Transform AddSheath(Transform torso, Transform pelvis, int wtype, int fam)
        {
            var p = Profile(wtype);
            var socket = SheathSocket(p, torso, pelvis);
            if (socket == null) return null;
            var w = Visual(wtype, fam, false);
            w.SetParent(socket, false);
            w.localPosition = Vector3.zero;
            w.localRotation = Quaternion.identity;
            w.localScale = Vector3.one;
            w.gameObject.AddComponent<SheathItem>();
            w.gameObject.SetActive(false);
            return socket;
        }

        /// The weapon's own geometry, in a frame whose +y is the shaft and whose origin is the grip.
        static void Fill(Transform hand, int wtype, int fam)
        {
            var p = Profile(wtype);
            bool adv = fam >= 2, a = Atl(fam);
            var pal = ArmorTech.P(Mathf.Max(fam, 0));
            Material metal = adv ? pal.Base : Art.Metal(new Color(0.55f, 0.42f, 0.25f), 0.55f, 0.8f);
            Material trim = adv ? pal.Trim : Art.Mat(new Color(0.34f, 0.21f, 0.12f), 0f, 0.25f);
            Material glow = adv ? pal.Glow : Art.Mat(new Color(0.9f, 0.6f, 0.2f), 0.4f, 0.4f);
            Material wood = Art.Mat(new Color(0.34f, 0.21f, 0.12f), 0f, 0.3f);
            int t = fam / 2;
            switch (wtype)
            {
                case 0: // knife: keris (Atlantean) or badik (Garudhar), blade forward — a full-size blade so the stab reads from the camera
                {
                    float len = a ? 0.5f + t * 0.04f : 0.46f + t * 0.035f;
                    Mk(hand, Rod(0.024f, 0.14f), trim, new Vector3(0, -0.07f, 0));
                    Mk(hand, Box(0.10f, 0.016f, 0.035f), trim, new Vector3(0, 0.075f, 0));   // guard wide enough to separate hilt and blade
                    Mk(hand, a ? MeshKit.Keris(len, 7, 0.04f) : MeshKit.CurvedBlade(len, 0.065f, 0.3f, 0.5f), metal, new Vector3(0, 0.08f, 0.0f));
                    if (adv) Mk(hand, Box(0.007f, len * 0.8f, 0.007f, 0.002f), glow, new Vector3(0, 0.12f + len * 0.38f, 0.02f));
                    Anchor(hand, "Tip", new Vector3(0, 0.08f + len, 0));
                    return;
                }
                case 1: // sword: pedang (Atlantean, straight) or mandau (Garudhar, curved), two hands
                    Mk(hand, Rod(0.02f, 0.3f), wood, new Vector3(0, -0.2f, 0));
                    Mk(hand, Box(0.2f, 0.02f, 0.04f), trim, new Vector3(0, 0.1f, 0));
                    Mk(hand, a ? MeshKit.Keris(0.85f + t * 0.06f, 0, 0.045f) : MeshKit.CurvedBlade(0.85f + t * 0.06f, 0.075f, 0.25f, 0.5f), metal, new Vector3(0, 0.11f, 0));
                    if (adv) Mk(hand, Box(0.008f, 0.6f, 0.008f, 0.003f), glow, new Vector3(0, 0.45f, 0.03f));
                    Grip2(hand, p.Grip2);
                    Anchor(hand, "Tip", new Vector3(0, 0.95f + t * 0.06f, 0));
                    return;
                case 2: // bow: busur. Origin = the grip; the belly bulges away from the archer (+z), the string chord is toward the archer.
                {
                    int seg = 8; float R = 0.5f; float depth = R * 0.45f;
                    for (int i = 0; i < seg; i++)
                    {
                        float a0 = Mathf.Lerp(-65f, 65f, i / (float)seg) * Mathf.Deg2Rad, a1 = Mathf.Lerp(-65f, 65f, (i + 1) / (float)seg) * Mathf.Deg2Rad;
                        var p0 = new Vector3(0, Mathf.Sin(a0) * R, (Mathf.Cos(a0) - 1f) * depth); var p1 = new Vector3(0, Mathf.Sin(a1) * R, (Mathf.Cos(a1) - 1f) * depth);
                        var d = p1 - p0;
                        var piece = Mk(hand, MeshKit.TaperedCapsule(0.016f, 0.014f, d.magnitude, 6, 1), (a && adv) ? trim : wood, p0);   // capsules hang down from their origin
                        piece.transform.localRotation = Quaternion.FromToRotation(Vector3.down, d);
                    }
                    Mk(hand, Box(0.03f, 0.12f, 0.03f), trim, Vector3.zero);
                    float endZ = (Mathf.Cos(65f * Mathf.Deg2Rad) - 1f) * depth, endY = Mathf.Sin(65f * Mathf.Deg2Rad) * R;
                    var nock = Anchor(hand, "Grip2", new Vector3(0, 0, endZ));       // where the drawing hand holds the string
                    var strMat = adv ? glow : Art.Mat(new Color(0.9f, 0.85f, 0.7f), 0f, 0.2f);
                    var sUp = Mk(hand, MeshKit.TaperedCapsule(0.004f, 0.004f, 1f, 4, 1), strMat, Vector3.zero);
                    var sDn = Mk(hand, MeshKit.TaperedCapsule(0.004f, 0.004f, 1f, 4, 1), strMat, Vector3.zero);
                    var bs = hand.gameObject.AddComponent<BowString>(); bs.Nock = nock; bs.Up = sUp.transform; bs.Down = sDn.transform;
                    bs.EndUp = new Vector3(0, endY, endZ); bs.EndDown = new Vector3(0, -endY, endZ);
                    // the arrow that waits on the string: shaft toward the bow belly, head out past the grip
                    var arrow = new GameObject("Arrow").transform; arrow.SetParent(nock, false);
                    Mk(arrow, Rod(0.006f, 0.7f), wood, Vector3.zero, new Vector3(90, 0, 0));
                    Mk(arrow, MeshKit.Lathe(new[] { new Vector2(0.001f, 0f), new Vector2(0.018f, 0.03f), new Vector2(0.014f, 0.06f), new Vector2(0.001f, 0.09f) }, 8), metal, new Vector3(0, 0, 0.7f), new Vector3(-90, 0, 0));
                    for (int i = 0; i < 3; i++) Mk(arrow, Box(0.002f, 0.05f, 0.09f), trim, new Vector3(0, 0, 0.06f), new Vector3(i * 60f, 0, 0));
                    arrow.gameObject.SetActive(false);
                    Anchor(hand, "Tip", new Vector3(0, 0, 0.2f));
                    return;
                }
                case 3: // gun: rail carbine (Atlantean) or lela (Garudhar, long flared barrel)
                    Mk(hand, Box(0.07f, 0.1f, 0.5f), metal, new Vector3(0, 0.02f, 0.2f));
                    Mk(hand, Box(0.06f, 0.12f, 0.22f), wood, new Vector3(0, -0.02f, -0.2f));
                    Mk(hand, MeshKit.Lathe(a ? new[] { new Vector2(0.02f, 0f), new Vector2(0.02f, 0.5f), new Vector2(0.03f, 0.52f), new Vector2(0.03f, 0.56f) } : new[] { new Vector2(0.025f, 0f), new Vector2(0.03f, 0.45f), new Vector2(0.05f, 0.55f), new Vector2(0.04f, 0.6f) }, 12), metal, new Vector3(0, 0.03f, 0.35f), new Vector3(90, 0, 0));
                    if (adv) for (int i = 0; i < 3; i++) Mk(hand, MeshKit.Torus(0.03f, 0.007f, 14, 5), glow, new Vector3(0, 0.03f, 0.5f + i * 0.1f), new Vector3(90, 0, 0));
                    Mk(hand, Box(0.05f, 0.1f, 0.05f), trim, new Vector3(0, -0.07f, 0.05f));
                    if (fam >= 4)
                    {
                        // heavy launcher (a cetbang in lore terms): wide barrel with a flared muzzle and a glowing drum
                        Mk(hand, MeshKit.Lathe(new[] { new Vector2(0.05f, 0f), new Vector2(0.075f, 0.1f), new Vector2(0.075f, 0.5f), new Vector2(0.105f, 0.58f), new Vector2(0.095f, 0.62f), new Vector2(0.001f, 0.62f) }, 16, 1f, "Launcher"), metal, new Vector3(0, 0.05f, 0.18f), new Vector3(90, 0, 0));
                        Mk(hand, MeshKit.Torus(0.1f, 0.012f, 18, 5), glow, new Vector3(0, 0.05f, 0.76f), new Vector3(90, 0, 0));
                        Mk(hand, MeshKit.Torus(0.078f, 0.01f, 18, 5), glow, new Vector3(0, 0.05f, 0.42f), new Vector3(90, 0, 0));
                        Mk(hand, Box(0.16f, 0.1f, 0.2f, 0.03f), trim, new Vector3(0, 0.16f, 0.1f));
                    }
                    Grip2(hand, p.Grip2);   // fore-grip
                    Anchor(hand, "Muzzle", new Vector3(0, 0.03f, a ? 0.66f : 0.72f));
                    return;
                case 4: // mace: gada
                    Mk(hand, Rod(0.022f, 0.85f), wood, new Vector3(0, -0.25f, 0));
                    Mk(hand, MeshKit.Lathe(new[] { new Vector2(0.001f, 0f), new Vector2(0.07f, 0.03f), new Vector2(0.11f, 0.13f), new Vector2(0.1f, 0.22f), new Vector2(0.05f, 0.29f), new Vector2(0.001f, 0.31f) }, 14), metal, new Vector3(0, 0.55f, 0));
                    for (int i = 0; i < 8; i++) { float ang = i * 45f * Mathf.Deg2Rad; Mk(hand, MeshKit.Lathe(new[] { new Vector2(0.025f, 0f), new Vector2(0.001f, 0.05f) }, 6), trim, new Vector3(Mathf.Cos(ang) * 0.105f, 0.68f, Mathf.Sin(ang) * 0.105f), new Vector3(0, 0, -90f) + new Vector3(0, -i * 45f, 0)); }
                    if (adv) Mk(hand, MeshKit.Torus(0.1f, 0.012f, 20, 6), glow, new Vector3(0, 0.66f, 0));
                    Grip2(hand, p.Grip2);        // the left hand sits higher on the haft
                    Anchor(hand, "Tip", new Vector3(0, 0.66f, 0));
                    return;
                case 5: // staff: tongkat with a crystal (Atlantean) or ember-orb in a hornbill cradle (Garudhar)
                    Mk(hand, Rod(0.02f, 1.5f), wood, new Vector3(0, -0.5f, 0));
                    Mk(hand, MeshKit.Torus(0.035f, 0.01f, 12, 5), trim, new Vector3(0, 0.95f, 0));
                    if (a) { Mk(hand, Gem(0.055f, 0.13f), adv ? glow : Art.Mat(new Color(0.25f, 0.9f, 0.85f), 1.2f, 0.7f), new Vector3(0, 1.12f, 0)); }
                    else { Mk(hand, MeshKit.CurvedBlade(0.2f, 0.04f, 0.4f, 0.4f), trim, new Vector3(0.03f, 0.95f, 0), new Vector3(0, 0, -15f)); Mk(hand, MeshKit.Lathe(new[] { new Vector2(0.001f, -0.05f), new Vector2(0.05f, 0f), new Vector2(0.001f, 0.05f) }, 12), glow, new Vector3(0, 1.1f, 0)); }
                    if (fam >= 2)
                    {
                        // Surya head: a golden ring with radiating spikes around the stone, like the eight-rayed Majapahit sun
                        var ring = new GameObject("Surya").transform; ring.SetParent(hand, false); ring.localPosition = new Vector3(0, 1.12f, 0);
                        Mk(ring, MeshKit.Torus(0.13f, 0.013f, 28, 6), trim, Vector3.zero, new Vector3(90, 0, 0));
                        int rays = fam >= 4 ? 14 : 10;
                        for (int k = 0; k < rays; k++)
                        {
                            float ang = k * 360f / rays; var dir = Quaternion.Euler(0, 0, ang) * Vector3.up;
                            var sp = Mk(ring, MeshKit.TaperedCapsule(0.018f, 0.002f, k % 2 == 0 ? 0.13f : 0.08f, 6, 1), trim, dir * 0.135f);
                            sp.transform.localRotation = Quaternion.FromToRotation(Vector3.down, -dir);
                        }
                        ring.gameObject.AddComponent<Ambient>().PulseAmp = 0.03f;
                    }
                    Grip2(hand, p.Grip2);        // wide grip: about a third of the staff left over at each end
                    Anchor(hand, "Tip", new Vector3(0, 1.12f, 0));
                    return;
                case 6: // spear (tombak): long shaft, leaf-shaped head, a red tassel under it; origin = the rear hand
                {
                    Mk(hand, Rod(0.016f, 1.75f), wood, new Vector3(0, -0.5f, 0));
                    Mk(hand, MeshKit.Torus(0.024f, 0.008f, 12, 5), trim, new Vector3(0, 1.22f, 0));
                    Mk(hand, MeshKit.Lathe(new[] { new Vector2(0.02f, 0f), new Vector2(0.03f, 0.04f), new Vector2(0.001f, 0.06f) }, 10, 1f, "Socket"), trim, new Vector3(0, 1.2f, 0));
                    var leaf = Mk(hand, MeshKit.Lathe(new[] { new Vector2(0.001f, 0f), new Vector2(0.045f + t * 0.008f, 0.07f), new Vector2(0.04f, 0.17f), new Vector2(0.018f, 0.27f), new Vector2(0.001f, 0.36f + t * 0.03f) }, 12, 1f, "SpearHead"), metal, new Vector3(0, 1.26f, 0));
                    leaf.transform.localScale = new Vector3(1f, 1f, 0.32f);
                    if (adv) Mk(hand, Box(0.006f, 0.28f, 0.006f, 0.002f), glow, new Vector3(0, 1.42f, 0.0f));
                    var tassel = Art.Mat(new Color(0.78f, 0.08f, 0.08f), 0f, 0.4f);
                    for (int k = 0; k < 9; k++)
                    {
                        float ang = k * 40f * Mathf.Deg2Rad;
                        var tf = Mk(hand, MeshKit.TaperedCapsule(0.012f, 0.002f, 0.16f + (k % 2) * 0.04f, 5, 1), tassel, new Vector3(Mathf.Cos(ang) * 0.025f, 1.2f, Mathf.Sin(ang) * 0.025f));
                        tf.transform.localRotation = Quaternion.FromToRotation(Vector3.down, new Vector3(Mathf.Cos(ang) * 0.5f, -1f, Mathf.Sin(ang) * 0.5f));
                    }
                    Grip2(hand, p.Grip2);
                    Anchor(hand, "Tip", new Vector3(0, 1.58f, 0));
                    return;
                }
                default: // special
                    if (a)
                    {
                        // Cakra Lattice: a bladed disc held in each hand, a light tether between.
                        foreach (int s in new[] { -1, 1 })
                        {
                            var disc = new GameObject("Cakra").transform; disc.SetParent(hand, false); disc.localPosition = new Vector3(s * 0.12f, 0.05f, 0.12f);
                            disc.localRotation = Quaternion.Euler(0, 0, s * 20f);
                            Mk(disc, MeshKit.Torus(0.17f, 0.018f, 28, 6), metal, Vector3.zero, new Vector3(90, 0, 0));
                            for (int k = 0; k < 8; k++) Mk(disc, MeshKit.CurvedBlade(0.1f, 0.025f, 0f, 0.3f), trim, Quaternion.Euler(0, k * 45f, 0) * new Vector3(0, 0, 0.17f), new Vector3(90, k * 45f, 0));
                            Mk(disc, MeshKit.Torus(0.12f, 0.01f, 24, 5), glow, Vector3.zero, new Vector3(90, 0, 0));
                        }
                    }
                    else
                    {
                        // Kipas Api: a steel war fan of ribs, edged in flame light.
                        for (int k = -3; k <= 3; k++) Mk(hand, MeshKit.CurvedBlade(0.42f, 0.05f, 0.05f, 0.3f), metal, new Vector3(0, 0, 0.02f), new Vector3(0, 0, k * 17f)).transform.localScale = new Vector3(1f, 1f, 0.5f);
                        Mk(hand, MeshKit.Torus(0.36f, 0.008f, 24, 5), glow, new Vector3(0, 0.1f, 0.02f), new Vector3(90, 0, 0)).transform.localScale = new Vector3(1f, 1f, 0.4f);
                        Mk(hand, Rod(0.015f, 0.14f), trim, new Vector3(0, -0.1f, 0));
                    }
                    Grip2(hand, p.Grip2);
                    Anchor(hand, "Tip", new Vector3(0.12f, 0.05f, 0.29f));   // the right disc's rim: trail and cast origin
                    return;
            }
        }
    }

    /// Draws the bow string as two segments from the limb tips to the nock (the drawing hand).
    [DefaultExecutionOrder(200)]
    public sealed class BowString : MonoBehaviour
    {
        public Transform Nock, Up, Down; public Vector3 EndUp, EndDown;
        void LateUpdate()
        {
            if (Nock == null) return;
            Seg(Up, EndUp, Nock.localPosition); Seg(Down, EndDown, Nock.localPosition);
        }
        void Seg(Transform t, Vector3 a, Vector3 b)
        {
            var d = b - a; float len = d.magnitude;
            t.localPosition = a; t.localScale = new Vector3(1f, Mathf.Max(len, 0.01f), 1f);
            t.localRotation = Quaternion.FromToRotation(Vector3.down, d);
        }
    }
}
