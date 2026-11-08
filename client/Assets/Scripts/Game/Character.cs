using UnityEngine;

namespace Lemurian
{
    /// Assembles a player body from smooth meshes and dresses it from the server's `look` bytes.
    /// look[i]: bits 4-7 = set tier + 1 (1..=10), bits 0-2 = weapon type, bit 3 = relaxed stance; 0 = nothing worn there.
    /// Ten sets per people no longer fit a family id in three bits, so the family is rebuilt from the tier and the character's people.
    public static class Character
    {
        static readonly Color[] ClassCloth =
        {
            new Color(0.22f, 0.38f, 0.44f), new Color(0.50f, 0.34f, 0.18f), new Color(0.30f, 0.34f, 0.44f),
            new Color(0.52f, 0.14f, 0.11f), new Color(0.70f, 0.62f, 0.46f), new Color(0.36f, 0.14f, 0.26f),
        };
        static readonly Color[] WeaponMetal =
        {
            new Color(0.55f, 0.56f, 0.60f), new Color(0.68f, 0.46f, 0.22f), new Color(0.62f, 0.52f, 0.30f),
            new Color(0.80f, 0.62f, 0.24f), new Color(0.64f, 0.66f, 0.70f), new Color(0.96f, 0.79f, 0.30f),
        };

        /// Atlantean classes 1-3 are human, Garudhar classes 4-6 are forge-born iron. LEMURIAN_RACE=0/1/2 forces a race for look tests.
        public static int RaceOf(int cls)
        {
            var o = System.Environment.GetEnvironmentVariable("LEMURIAN_RACE");
            if (!string.IsNullOrEmpty(o) && int.TryParse(o, out var r)) return Mathf.Clamp(r, 0, 2);
            return cls >= 4 ? CharacterBody.Iron : CharacterBody.Human;
        }

        /// Family id of a worn slot (0..19, even Garudhar, odd Atlantean), or -1 for an empty slot.
        public static int Fam(byte[] look, int slot, int cls)
        {
            if (look == null || slot >= look.Length || look[slot] == 0) return -1;
            int tier = ((look[slot] >> 4) & 15) - 1;
            if (tier < 0) return -1;
            return tier * 2 + (cls <= 3 ? 1 : 0);
        }
        static Material Cloth(Color c) { return Art.Mat(c, 0f, 0.25f); }

        public static GameObject Build(bool me, int cls, byte[] look, bool armed = true, float scale = 1f, bool allowVrm = false, byte[] app = null, bool showHair = true)
        {
            cls = Mathf.Clamp(cls, 1, 6);
            if (allowVrm && System.Environment.GetEnvironmentVariable("LEMURIAN_NOVRM") == null)
            {
                // One VRoid model per race: Atlantean_Male.vrm for classes 1-3, Garudhar_Male.vrm for 4-6 (falls back to the procedural body when the file is missing).
                var v = VrmBody.Build(cls >= 4 ? "Garudhar_Male" : "Atlantean_Male", me, scale, cls, look, armed, app);
                if (v != null) return v;
            }
            var root = new GameObject(me ? "Me" : "Player");
            var vis = new GameObject("Visual").transform;
            vis.SetParent(root.transform, false);
            bool ember = cls >= 4;
            var skinC = ember ? new Color(0.66f, 0.45f, 0.32f) : new Color(0.76f, 0.57f, 0.42f);
            var skin = Art.Mat(skinC, 0f, 0.35f);
            var tunic = Cloth(ClassCloth[cls - 1]);
            var pants = Cloth(new Color(ClassCloth[cls - 1].r * 0.55f, ClassCloth[cls - 1].g * 0.55f, ClassCloth[cls - 1].b * 0.55f, 1f));

            // ---- skeleton of pivots
            var pelvis = Pivot(vis, "Pelvis", new Vector3(0, 1.0f, 0));
            var torso = Pivot(vis, "Torso", new Vector3(0, 1.32f, 0));
            var head = Pivot(vis, "Head", new Vector3(0, 1.80f, 0));
            var legL = Pivot(vis, "LegL", new Vector3(-0.1f, 0.95f, 0)); var legR = Pivot(vis, "LegR", new Vector3(0.1f, 0.95f, 0));
            var armL = Pivot(vis, "ArmL", new Vector3(-0.28f, 1.50f, 0)); var armR = Pivot(vis, "ArmR", new Vector3(0.28f, 1.50f, 0));
            var shinL = Pivot(legL, "Shin", new Vector3(0, -0.43f, 0)); var shinR = Pivot(legR, "Shin", new Vector3(0, -0.43f, 0));
            var foreL = Pivot(armL, "Fore", new Vector3(0, -0.28f, 0)); var foreR = Pivot(armR, "Fore", new Vector3(0, -0.28f, 0));
            foreL.localRotation = Quaternion.Euler(-14f, 0, 0); foreR.localRotation = Quaternion.Euler(-14f, 0, 0);

            // ---- body: silhouette depends on the race (human, elf or forge-born iron)
            int race = RaceOf(cls);
            var rig = new CharacterBody.Rig { Vis = vis, Pelvis = pelvis, Torso = torso, Head = head, LegL = legL, LegR = legR, ArmL = armL, ArmR = armR };
            if (race == CharacterBody.Iron) CharacterBody.IronBody(rig, ClassCloth[cls - 1] * 1.15f);
            else
            {
                Color hairC = cls == 6 ? new Color(0.28f, 0.08f, 0.10f) : race == CharacterBody.Elf ? new Color(0.82f, 0.78f, 0.62f) : new Color(0.10f, 0.08f, 0.06f);
                var sk = race == CharacterBody.Elf ? new Color(0.84f, 0.72f, 0.60f) : skinC;
                CharacterBody.Organic(rig, race, cls, sk, hairC, tunic, pants, showHair && Fam(look, 0, cls) < 0, cls == 6 || cls == 2 || race == CharacterBody.Elf);
            }

            float bodyScale = WeaponKit.BodyScale(head.localPosition.y);
            int hold = Dress(pelvis, torso, head, legL, legR, armL, armR, shinL, shinR, foreL, foreR, cls, look, armed, null, null, bodyScale);

            vis.localScale = Vector3.one * 1.0f;
            root.transform.localScale = Vector3.one * 0.98f * scale;
            var a = root.AddComponent<ActorAnim>();
            a.Visual = vis; a.LegL = legL; a.LegR = legR; a.ArmL = armL; a.ArmR = armR;
            a.RigMount = hold == 2; a.WeaponType = LastWeaponType;
            if (a.WeaponType >= 0) { var wp = WeaponKit.Profile(a.WeaponType); a.TwoHand = wp.TwoHanded; a.GripR = wp.GripR; a.GripL = wp.GripL; }
            // a drawn weapon closes the weapon hand (the pose strips say the rest of the hand acting)
            a.HasWeapon = armed && (DevWeapon >= 0 || (look != null && look.Length > 5 && look[5] != 0));
            // The procedural body has joints of its own: the shin and forearm pivots exist under the thigh and
            // upper arm, so hand them to the animator and the stride folds at the knee and elbow.
            a.KneeL = shinL; a.KneeR = shinR; a.LLower = foreL; a.RLower = foreR; a.Head = head;
            // trunk, wrists and finger joints: the pose tables turn these too (lean, hand rotation, open/closed hands)
            a.Chest = torso;
            // The iron body has no fingers of its own; a plain hand anchor still gives the off-hand grip IK
            // something to aim with, so such a body can carry two-handed weapons too.
            a.WristL = rig.WristL != null ? rig.WristL : HandAnchor(foreL);
            a.WristR = rig.WristR != null ? rig.WristR : HandAnchor(foreR);
            if (rig.FingersL != null && rig.FingersR != null)
            {
                var fs = new System.Collections.Generic.List<Transform>(rig.FingersL.Length * 2);
                fs.AddRange(rig.FingersL); fs.AddRange(rig.FingersR);
                a.Fingers = fs.ToArray();
                // knuckles fold hardest, the tips follow, the thumb a little less; both hands are built the same way
                var deg = new float[fs.Count];
                var left = new bool[fs.Count];
                var axis = new Vector3[fs.Count];
                var group = new int[fs.Count];
                for (int i = 0; i < fs.Count; i++)
                {
                    int j = i % 9;   // 0..7 knuckle/tip pairs, 8 thumb
                    deg[i] = j == 8 ? 52f : j % 2 == 0 ? 82f : 76f;
                    left[i] = i < 9;
                    axis[i] = Vector3.right;
                    group[i] = j == 8 ? 2 : j < 2 ? 0 : 1;   // thumb, index, the rest
                }
                a.CurlDeg = deg; a.IsLeft = left; a.FingerAxis = axis; a.FingerGroup = group;
            }
            a.CaptureFingers();
            if (me) Art.PointLight(vis, new Vector3(0, 2.4f, 0), ember ? new Color(1f, 0.85f, 0.7f) : new Color(0.75f, 0.95f, 1f), 10f, 0.5f);
            return root;
        }

        /// Puts armor and the weapon on a set of body pivots. Works for the procedural body and for pivots riding on VRM bones.
        /// The two-handed weapon rig built by the last `Dress` call (VRM bodies); read right after the call.
        public static WeaponRig LastRig;

        /// Dev only: `LEMURIAN_DEV_WEAPON=<0..7>` puts that weapon type in every armed character's hands, so cast
        /// and attack screenshots can cover all eight without eight gear sets. -1 (off) in a normal build.
        static readonly int DevWeaponValue = int.TryParse(System.Environment.GetEnvironmentVariable("LEMURIAN_DEV_WEAPON"), out int dw) && dw >= 0 && dw <= 7 ? dw : -1;
        public static int DevWeapon => DevWeaponValue;
        /// The weapon class the last `Dress` call put in hand (-1 none), so the animator can take its grip pose.
        public static int LastWeaponType = -1;

        public static int Dress(Transform pelvis, Transform torso, Transform head, Transform legL, Transform legR, Transform armL, Transform armR,
                                 Transform shinL, Transform shinR, Transform foreL, Transform foreR, int cls, byte[] look, bool armed, Transform palmR = null, Transform vis = null,
                                 float bodyScale = 1f)
        {
            bool ember = cls >= 4;
            
            int f;
            if ((f = Fam(look, 0, cls)) >= 0) Armor.Head(head, f);
            if ((f = Fam(look, 1, cls)) >= 0) Armor.Upper(torso, armL, armR, f);
            if ((f = Fam(look, 2, cls)) >= 0) Armor.Lower(pelvis, legL, legR, f, shinL, shinR);
            if ((f = Fam(look, 3, cls)) >= 0) { Armor.Gloves(foreL, f); Armor.Gloves(foreR, f); }
            if ((f = Fam(look, 4, cls)) >= 0) { Armor.Boots(shinL, f); Armor.Boots(shinR, f); }
            int shieldFam = Fam(look, 6, cls);
            int wf = Fam(look, 5, cls); if (wf < 0) wf = ember ? 0 : 1;
            int wt = look != null && look.Length > 5 && look[5] != 0 ? look[5] & 7 : -1; // weapon type in the low three bits
            if (DevWeapon >= 0) wt = DevWeapon;   // dev: force one weapon type so every cast and attack pose can be shot on one character
            LastWeaponType = -1;
            if (armed)
            {
                LastRig = null;
                var wp = wt >= 0 ? WeaponKit.Profile(wt) : null;
                if (wt >= 0 && wt <= 7 && vis != null)
                {
                    // mounted on the body frame, hands solved by IK; a knife carries its shield in front of the chest
                    LastRig = WeaponKit.BuildRig(vis, wt, wf);
                    LastWeaponType = wt;
                    if (wt == 0 && shieldFam >= 0) WeaponKit.AddShield(LastRig, vis, shieldFam);
                    return 2;
                }
                if (wt >= 0)
                {
                    // The weapon hangs from a named socket under the holding hand (the palm on a VRM, the wrist
                    // pivot on a procedural body). A stowed copy waits on the back or hip. The bow is the one
                    // class carried in the left hand; everything else hangs from the right.
                    var bone = wp.PrimaryL ? foreL : palmR != null ? palmR : foreR;
                    var socket = WeaponKit.OpenSocket(bone, wp.PrimaryL ? "Socket_Weapon_L" : "Socket_Weapon_R",
                        palmR != null && !wp.PrimaryL ? Vector3.zero : new Vector3(0f, -0.30f, 0.02f), wp.SocketEuler, bodyScale);
                    LastWeaponType = wt;
                    WeaponKit.AddSheath(torso, pelvis, wt, wf);
                    return WeaponKit.Build(socket, wt, wf) ? 1 : 0;
                }
                Weapon(foreR, cls, wf, look != null && look[5] != 0);
            }
            if (shieldFam >= 0 && LastRig == null) Armor.Shield(foreL, shieldFam);
            return 0;
        }

        static Transform Pivot(Transform parent, string name, Vector3 pos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            return t;
        }

        /// A hand anchor where the wrist sits on a body without modelled fingers (the iron body): the two-bone
        /// arm solve ends here instead of on a hand.
        static Transform HandAnchor(Transform fore)
        {
            var t = fore.Find("HandAnchor");
            if (t == null) { t = new GameObject("HandAnchor").transform; t.SetParent(fore, false); t.localPosition = new Vector3(0f, -0.30f, 0.02f); }
            return t;
        }

        static Vector2[] Sphere(float rx, float ry, float rz)
        {
            var p = new Vector2[9];
            float r = (rx + rz) * 0.5f;
            for (int i = 0; i < 9; i++) { float a = -Mathf.PI * 0.5f + i / 8f * Mathf.PI; p[i] = new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * ry); }
            return p;
        }

        // ================================================================== weapons (anchor: forearm; hand at y=-0.30)

        static void Weapon(Transform fore, int cls, int fam, bool worn)
        {
            var hand = new GameObject("Weapon").transform;
            hand.SetParent(fore, false);
            hand.localPosition = new Vector3(0, -0.30f, 0.02f);
            hand.gameObject.AddComponent<StanceItem>();
            Color metal = WeaponMetal[Mathf.Clamp(fam, 0, 5)];
            var met = Art.Metal(metal, 0.7f, 0.9f);
            var wood = Cloth(new Color(0.34f, 0.21f, 0.12f));
            var wrap = Cloth(fam == 0 ? new Color(0.62f, 0.10f, 0.10f) : fam == 5 ? new Color(0.72f, 0.09f, 0.09f) : new Color(0.20f, 0.16f, 0.12f));
            var crystal = Art.Mat(new Color(0.25f, 0.9f, 0.85f), 1.6f, 0.9f);
            var ember = Art.Mat(new Color(1f, 0.5f, 0.14f), 1.8f, 0.9f);
            switch (cls)
            {
                case 1: // rail carbine with a keris bayonet under the barrel
                    Armor.Mk(hand, MeshKit.RoundedBox(new Vector3(0.07f, 0.1f, 0.5f), 0.02f, 3), met, new Vector3(0, 0.0f, 0.15f));
                    Armor.Mk(hand, MeshKit.RoundedBox(new Vector3(0.06f, 0.12f, 0.22f), 0.02f, 3), wood, new Vector3(0, -0.02f, -0.22f));
                    Armor.Mk(hand, MeshKit.Lathe(new[] { new Vector2(0.02f, 0f), new Vector2(0.02f, 0.42f), new Vector2(0.028f, 0.43f), new Vector2(0.028f, 0.46f), new Vector2(0.012f, 0.47f) }, 12), met, new Vector3(0, 0.02f, 0.38f), new Vector3(90, 0, 0));
                    for (int i = 0; i < 3; i++) Armor.Mk(hand, MeshKit.Torus(0.03f, 0.009f, 14, 6), crystal, new Vector3(0, 0.02f, 0.46f + i * 0.09f), new Vector3(90, 0, 0));
                    Armor.Mk(hand, MeshKit.Keris(0.3f, 7, 0.028f), met, new Vector3(0, -0.075f, 0.34f), new Vector3(90, 0, 0));
                    break;
                case 2: // wrench-mallet
                    Armor.Mk(hand, MeshKit.Lathe(new[] { new Vector2(0.022f, -0.12f), new Vector2(0.022f, 0.42f), new Vector2(0.026f, 0.43f) }, 12), wood, Vector3.zero, new Vector3(-12f, 0, 0));
                    Armor.Mk(hand, MeshKit.RoundedBox(new Vector3(0.17f, 0.11f, 0.11f), 0.03f, 4), met, new Vector3(0, 0.46f, 0.06f), new Vector3(-12f, 0, 0));
                    Armor.Mk(hand, MeshKit.Torus(0.05f, 0.012f, 16, 6), Art.Metal(new Color(0.8f, 0.6f, 0.25f), 0.7f, 0.9f), new Vector3(0, 0.46f, 0.12f), new Vector3(78f, 0, 0));
                    break;
                case 3: // gada mace
                    Armor.Mk(hand, MeshKit.Lathe(new[] { new Vector2(0.024f, -0.1f), new Vector2(0.024f, 0.40f) }, 12), wood, Vector3.zero, new Vector3(-10f, 0, 0));
                    Armor.Mk(hand, MeshKit.Lathe(new[] { new Vector2(0.03f, 0.40f), new Vector2(0.08f, 0.46f), new Vector2(0.1f, 0.54f), new Vector2(0.075f, 0.62f), new Vector2(0.02f, 0.66f) }, 14), met, Vector3.zero, new Vector3(-10f, 0, 0));
                    Armor.Mk(hand, MeshKit.Torus(0.1f, 0.012f, 16, 6), crystal, new Vector3(0, 0.5f, 0.09f), new Vector3(-10f, 0, 0));
                    break;
                case 4: // mandau: curved single-edge blade, antler hilt, feather tuft
                    Armor.Mk(hand, MeshKit.CurvedBlade(0.62f, 0.075f, 0.14f, 0.55f), met, new Vector3(0, 0.06f, 0.0f), new Vector3(-8f, 0, 0));
                    Armor.Mk(hand, MeshKit.Lathe(new[] { new Vector2(0.02f, -0.12f), new Vector2(0.026f, -0.05f), new Vector2(0.022f, 0.0f), new Vector2(0.03f, 0.04f) }, 10), Cloth(new Color(0.86f, 0.82f, 0.70f)), Vector3.zero, new Vector3(-8f, 0, 0));
                    Armor.Mk(hand, MeshKit.RoundedBox(new Vector3(0.1f, 0.02f, 0.035f), 0.008f, 2), met, new Vector3(0, 0.05f, 0));
                    Armor.Mk(hand, MeshKit.CurvedBlade(0.14f, 0.03f, 0.5f, 0.3f), Cloth(Color.black), new Vector3(0, -0.12f, -0.02f), new Vector3(150f, 0, 0));
                    break;
                case 5: // kujang: crescent blade with a hook and a belly
                    Armor.Mk(hand, MeshKit.CurvedBlade(0.5f, 0.085f, 0.22f, 0.8f, true), met, new Vector3(0, 0.05f, 0), new Vector3(-8f, 0, 0));
                    Armor.Mk(hand, MeshKit.Lathe(new[] { new Vector2(0.018f, -0.12f), new Vector2(0.026f, 0.0f), new Vector2(0.02f, 0.04f) }, 10), wrap, Vector3.zero, new Vector3(-8f, 0, 0));
                    break;
                default: // staff topped with a carved hornbill and an ember
                    Armor.Mk(hand, MeshKit.Lathe(new[] { new Vector2(0.02f, -0.5f), new Vector2(0.02f, 1.0f), new Vector2(0.032f, 1.04f), new Vector2(0.03f, 1.1f) }, 10), wood, Vector3.zero);
                    Armor.Mk(hand, MeshKit.Lathe(new[] { new Vector2(0.002f, 1.1f), new Vector2(0.045f, 1.16f), new Vector2(0.05f, 1.24f), new Vector2(0.02f, 1.3f) }, 12), met, Vector3.zero);
                    Armor.Mk(hand, MeshKit.CurvedBlade(0.15f, 0.04f, 0.1f, 0.3f), met, new Vector3(0, 1.22f, 0.04f), new Vector3(70f, 0, 0));
                    var orb = Armor.Mk(hand, MeshKit.Lathe(Sphere(0.06f, 0.06f, 0.06f), 14), ember, new Vector3(0, 1.38f, 0));
                    var amb = orb.AddComponent<Ambient>(); amb.PulseAmp = 0.1f; amb.BobAmp = 0.02f;
                    amb.Glow = Art.PointLight(orb.transform, Vector3.zero, new Color(1f, 0.55f, 0.2f), 6f, 0.9f);
                    break;
            }
        }
    }
}
