using UnityEngine;

namespace Lemurian
{
    /// Race-specific naked bodies, before armor. Three silhouettes, readable without any gear:
    ///   Human  (Atlantean): ordinary proportions, short ears, hair.
    ///   Elf    (Lemurian): taller and slender, long swept-back ears, big eyes, long hair.
    ///   Iron   (Garudhar): "forge-born" living metal: plated limbs, visor face, ember seams.
    public static class CharacterBody
    {
        public const int Human = 0, Elf = 1, Iron = 2;

        static GameObject M(Transform p, Mesh m, Material mat, Vector3 pos, Vector3 euler, Vector3 scale)
        {
            var g = Armor.Mk(p, m, mat, pos, euler, 1f);
            g.transform.localScale = scale;
            return g;
        }
        /// Limb hanging down from y=0 with a muscle bulge at `bulgeAt` (0..1 of the length): shoulder/hip cap, belly, taper to the joint.
        static Mesh Limb(float rTop, float rBulge, float rEnd, float length, float bulgeAt = 0.35f)
        {
            var pts = new System.Collections.Generic.List<Vector2>();
            int n = 9;
            pts.Add(new Vector2(0.001f, -length - rEnd * 0.9f));
            pts.Add(new Vector2(rEnd * 0.62f, -length - rEnd * 0.55f));
            for (int i = n; i >= 0; i--)
            {
                float t = i / (float)n;                                     // 0 at top, 1 at the joint
                float r = t < bulgeAt ? Mathf.Lerp(rTop, rBulge, Mathf.SmoothStep(0f, 1f, t / bulgeAt)) : Mathf.Lerp(rBulge, rEnd, Mathf.SmoothStep(0f, 1f, (t - bulgeAt) / (1f - bulgeAt)));
                pts.Add(new Vector2(r, -t * length));
            }
            pts.Add(new Vector2(rTop * 0.7f, rTop * 0.6f));
            pts.Add(new Vector2(0.001f, rTop * 0.8f));
            return MeshKit.Lathe(pts.ToArray(), 14, 1f, "Limb");
        }

        static Vector2[] Egg(params float[] rh)
        {
            var p = new Vector2[rh.Length / 2];
            for (int i = 0; i < p.Length; i++) p[i] = new Vector2(rh[i * 2], rh[i * 2 + 1]);
            return p;
        }

        /// A ball profile around the lathe axis: used for eyes, irises and pupils, squashed by the caller's
        /// scale. A pointed Egg profile made the eye protrude at the centre and hide the iris behind it.
        static readonly Vector2[] EyeBall =
            { new Vector2(0.001f, -0.010f), new Vector2(0.012f, -0.005f), new Vector2(0.016f, 0f), new Vector2(0.012f, 0.005f), new Vector2(0.001f, 0.010f) };

        // ================================================================== human and elf

        public struct Rig
        {
            public Transform Vis;
            public Transform Pelvis, Torso, Head, LegL, LegR, ArmL, ArmR;
            // wrists and fingers: the hand turns on the wrist and the fingers fold one joint at a time, so a
            // drawn hand can open and close over the course of a pose instead of staying one rigid block.
            public Transform WristL, WristR;
            public Transform[] FingersL, FingersR;
        }

        public static void Organic(Rig r, int race, int cls, Color skinC, Color hairC, Material tunic, Material pants, bool hair, bool longHair)
        {
            bool elf = race == Elf;
            var skin = Art.Mat(skinC, 0f, 0.38f);
            float w = elf ? 0.92f : 1f;

            // torso: oval loft (waist -> chest -> shoulders -> neck base)
            var chest = MeshKit.Lathe(Egg(0.105f, -0.27f, 0.12f, -0.2f, 0.135f, -0.08f, 0.17f, 0.06f, 0.205f, 0.16f, 0.2f, 0.215f, 0.12f, 0.265f, 0.06f, 0.285f), 20, 1f, "Torso");
            M(r.Torso, chest, tunic, Vector3.zero, Vector3.zero, new Vector3(w * (elf ? 1f : 1.04f), 1f, 0.6f));
            // pectorals
            foreach (int sd in new[] { -1, 1 })
                M(r.Torso, MeshKit.Lathe(Egg(0.001f, -0.05f, 0.07f, -0.03f, 0.085f, 0.01f, 0.07f, 0.05f, 0.001f, 0.07f), 12, 1f, "Pec"), tunic, new Vector3(sd * 0.075f * w, 0.15f, 0.045f), new Vector3(0, 0, 0), new Vector3(1f, 0.8f, 0.6f));
            // belt and chest definition
            M(r.Torso, MeshKit.Torus(0.125f, 0.018f, 18, 6), Art.Mat(new Color(0.25f, 0.16f, 0.1f), 0f, 0.3f), new Vector3(0, -0.245f, 0), Vector3.zero, new Vector3(w, 1f, 0.66f));
            M(r.Pelvis, MeshKit.Lathe(Egg(0.10f, -0.12f, 0.155f, -0.07f, 0.165f, 0.02f, 0.13f, 0.11f), 16, 1f, "Hips"), pants, Vector3.zero, Vector3.zero, new Vector3(w, 1f, 0.68f));
            // neck + shoulder caps
            Armor.Mk(r.Torso, MeshKit.TaperedCapsule(0.045f, 0.05f, 0.1f), skin, new Vector3(0, 0.33f, 0));
            foreach (var a in new[] { r.ArmL, r.ArmR }) M(a, MeshKit.Lathe(Egg(0.001f, -0.07f, 0.06f, -0.05f, 0.075f, 0f, 0.06f, 0.05f, 0.001f, 0.07f), 12, 1f, "Shoulder"), tunic, Vector3.zero, Vector3.zero, Vector3.one);

            // head: egg with a jaw, brow, nose, mouth, ears
            // Jaw: the old profile pinched to a point at the chin, which read as a mask. It now keeps a
            // little width through the mandible and rounds off below, so the mouth has a face to sit on.
            var headMesh = MeshKit.Lathe(Egg(0.001f, -0.135f, 0.048f, -0.126f, 0.080f, -0.104f, 0.10f, -0.06f, 0.115f, 0.01f, 0.112f, 0.07f, 0.09f, 0.118f, 0.04f, 0.14f, 0.001f, 0.145f), 18, 1f, "Head");
            M(r.Head, headMesh, skin, new Vector3(0, -0.01f, 0), Vector3.zero, new Vector3(elf ? 0.9f : 1f, 1f, 1.02f));
            // Nose: a short bridge with a wider root and a ball tip. The old one ran 5 cm off the face and
            // read as a beak; this one stands about 1.5 cm proud, which is what a nose actually does.
            M(r.Head, MeshKit.Lathe(Egg(0.001f, -0.014f, 0.019f, -0.009f, 0.023f, 0.002f, 0.015f, 0.010f, 0.001f, 0.013f), 10, 1f, "Nose"), skin, new Vector3(0, -0.028f, 0.103f), new Vector3(80f, 0, 0), new Vector3(1f, 1f, 1f));
            var dark = Art.Mat(new Color(0.07f, 0.05f, 0.05f), 0f, 0.7f);
            // Mouth: the slit sits between a shaded upper lip and a fuller lower one, so it reads as a mouth
            // rather than a drawn line.
            // Mouth sits high on the jaw, in the wide part of the face. Low on the chin it fell into the
            // taper and vanished into the skin; here it stands a few millimetres proud of the cheek.
            var lip = Art.Mat(Color.Lerp(skinC, new Color(0.55f, 0.2f, 0.18f), 0.34f), 0f, 0.5f);
            // One dark line with a full lower lip under it. A coloured upper lip on top made two bars and
            // read as a moustache at three metres; the line alone is a mouth.
            var mouthLine = M(r.Head, MeshKit.RoundedBox(new Vector3(0.046f, 0.0034f, 0.007f), 0.0017f, 2), Art.Mat(new Color(0.26f, 0.13f, 0.12f), 0f, 0.45f), new Vector3(0, -0.0545f, 0.104f), Vector3.zero, Vector3.one);
            mouthLine.name = "MouthLine";
            var mouthLip = M(r.Head, MeshKit.RoundedBox(new Vector3(0.044f, 0.010f, 0.008f), 0.005f, 2), lip, new Vector3(0, -0.0605f, 0.101f), new Vector3(-6f, 0f, 0f), Vector3.one);
            mouthLip.name = "MouthLip";
            // Nostrils sit under the bridge, small enough to suggest the nose without drawing a mask on him.
            for (int s = -1; s <= 1; s += 2)
                Art.Ball(r.Head, new Vector3(s * 0.012f, -0.035f, 0.103f), Vector3.one * 0.0075f, Art.Mat(new Color(0.09f, 0.06f, 0.05f), 0f, 0.3f));
            float eyeR = elf ? 1.35f : 1.2f;
            Color iris = elf ? new Color(0.25f, 0.65f, 0.55f) : new Color(0.34f, 0.21f, 0.11f);
            for (int s = -1; s <= 1; s += 2)
            {
                float ex = s * (elf ? 0.039f : 0.043f);
                // The eye is a flattened ball, not a pointed lens: the lens's tip poked through the lid and the
                // iris hid behind the white's bulge. A ball keeps a smooth front for the iris to sit on, and
                // the white is wide enough to show at both corners of the eye.
                M(r.Head, MeshKit.Lathe(EyeBall, 12, 1f, "EyeW"), Art.Mat(new Color(0.94f, 0.93f, 0.90f), 0f, 0.55f), new Vector3(ex, 0.018f, 0.1055f), new Vector3(90, 0, 0), new Vector3(1.17f, 0.50f, 0.68f) * eyeR);
                // Iris disc, proud of the white by a millimetre, with a smaller black disc as the pupil.
                M(r.Head, MeshKit.Lathe(EyeBall, 10, 1f, "Iris"), Art.Mat(iris, 0f, 0.8f), new Vector3(ex, 0.018f, 0.1102f), new Vector3(90, 0, 0), new Vector3(0.47f, 0.17f, 0.31f) * eyeR);
                M(r.Head, MeshKit.Lathe(EyeBall, 8, 1f, "Pupil"), dark, new Vector3(ex, 0.018f, 0.1118f), new Vector3(90, 0, 0), new Vector3(0.20f, 0.10f, 0.14f) * eyeR);
                // A pin of specular on the iris: without it the pupil is a hole and the face reads dead.
                // Named so Blink can hide it with the eye; left behind, it would be a white dot on a shut lid.
                var pin = Art.Ball(r.Head, new Vector3(ex - 0.005f, 0.0225f, 0.1138f), Vector3.one * 0.0038f, Art.Mat(new Color(0.95f, 0.96f, 0.94f), 0f, 0.7f));
                pin.name = "Catch";
                // Lids: a skin fold above and a thin one below, so the eye is seated. A proud ring around it
                // read as spectacles at close range, so the shading comes from these folds alone.
                M(r.Head, MeshKit.RoundedBox(new Vector3(0.052f, 0.009f, 0.009f), 0.004f, 2), skin, new Vector3(ex, 0.037f, 0.109f), new Vector3(0f, 0f, s * (elf ? 9f : 4f)), Vector3.one);
                M(r.Head, MeshKit.RoundedBox(new Vector3(0.046f, 0.006f, 0.008f), 0.003f, 2), skin, new Vector3(ex, 0.0005f, 0.109f), Vector3.zero, Vector3.one);
                M(r.Head, MeshKit.RoundedBox(new Vector3(0.040f, 0.008f, 0.012f), 0.003f, 2), Art.Mat(hairC, 0f, 0.4f), new Vector3(ex, 0.043f, 0.105f), new Vector3(0, 0, s * (elf ? 12f : 6f)), Vector3.one);
                if (elf)
                {
                    // long swept-back pointed ears (the elf mark)
                    var ear = M(r.Head, MeshKit.TaperedCapsule(0.026f, 0.006f, 0.2f, 8, 2), skin, new Vector3(s * 0.098f, 0.01f, -0.005f), Vector3.zero, new Vector3(1f, 1f, 0.35f));
                    ear.transform.localRotation = Quaternion.FromToRotation(Vector3.down, new Vector3(s * 0.85f, 0.28f, -0.45f).normalized);
                }
                // Ears stood inside the skull at 0.108 and never showed; mounted at the skin line and
                // flattened front-to-back, they read as ears from the side and only a lobe from the front.
                else M(r.Head, MeshKit.Lathe(Egg(0.001f, -0.032f, 0.024f, -0.018f, 0.028f, 0.008f, 0.001f, 0.034f), 10, 1f, "Ear"), skin, new Vector3(s * 0.112f, 0.002f, -0.006f), new Vector3(0f, s * -14f, s * 4f), new Vector3(0.55f, 1.05f, 0.85f));
            }
            // The face is complete: let it blink, and give it a jaw for NPC speech.
            r.Head.gameObject.AddComponent<Blink>();
            var jaw = r.Head.gameObject.AddComponent<JawMouth>();
            jaw.Line = r.Head.Find("MouthLine"); jaw.Lip = r.Head.Find("MouthLip");
            if (hair)
            {
                var hm = Art.Mat(hairC, 0f, 0.4f);
                // Tilt the cap so its rim rides above the brow at the front and reaches the nape at the back;
                // level, it leaves a bald band across the back of the skull.
                M(r.Head, MeshKit.Dome(0.136f, 0.132f), hm, new Vector3(0, 0.026f, -0.014f), new Vector3(-12f, 0, 0), Vector3.one);
                if (!longHair)
                {
                    var rngH = new System.Random(cls * 13 + 5);
                    for (int k = 0; k < 11; k++)
                    {
                        float a = k / 11f * Mathf.PI * 2f; float rr = 0.1f;
                        var dirp = new Vector3(Mathf.Cos(a) * rr, 0.07f + (float)rngH.NextDouble() * 0.05f, Mathf.Sin(a) * rr * 0.9f);
                        // No tufts over the brow: they hung down to eye level and curtained the face in front.
                        if (dirp.z > 0.045f && Mathf.Abs(dirp.x) < 0.085f) continue;
                        var tuft = M(r.Head, MeshKit.TaperedCapsule(0.03f, 0.004f, 0.11f + (float)rngH.NextDouble() * 0.06f, 6, 1), hm, dirp, Vector3.zero, Vector3.one);
                        tuft.transform.localRotation = Quaternion.FromToRotation(Vector3.down, new Vector3(dirp.x * 1.3f, 0.5f, dirp.z * 1.3f - 0.1f).normalized);
                    }
                }
                if (longHair) M(r.Head, MeshKit.TaperedCapsule(0.075f, 0.035f, elf ? 0.45f : 0.3f, 10, 3), hm, new Vector3(0, 0.02f, -0.1f), Vector3.zero, new Vector3(1f, 1f, 0.55f));
            }

            // arms and legs: one skinned tube per segment. The lower rings hand their weight to the joint bone, so
            // the surface folds through a knee or elbow instead of two rigid capsules meeting at an angle.
            foreach (var leg in new[] { r.LegL, r.LegR })
            {
                float lw = elf ? 0.9f : 1f;
                var shin = leg.Find("Shin");
                SkinKit.Limb(r.Vis, leg, shin, SkinKit.Taper(0.10f * lw, 0.098f * lw, 0.068f, 0.43f, 0.3f), 0.07f, pants, "Thigh");
                SkinKit.Limb(r.Vis, shin, shin, SkinKit.Taper(0.066f, 0.07f, 0.045f, 0.365f, 0.22f, 0.03f), 0.05f, pants, "Shin");
                // foot: heel + ball + toes
                M(shin, MeshKit.RoundedBox(new Vector3(0.095f, 0.065f, 0.25f), 0.028f, 3), skin, new Vector3(0, -0.395f, 0.055f), Vector3.zero, Vector3.one);
                M(shin, MeshKit.Lathe(Egg(0.001f, -0.03f, 0.04f, -0.015f, 0.045f, 0.0f, 0.001f, 0.03f), 8, 1f, "Toes"), skin, new Vector3(0, -0.395f, 0.18f), new Vector3(90, 0, 0), new Vector3(1.1f, 1f, 0.8f));
            }
            foreach (var arm in new[] { r.ArmL, r.ArmR })
            {
                var fore = arm.Find("Fore");
                SkinKit.Limb(r.Vis, arm, fore, SkinKit.Taper(0.062f, 0.064f, 0.049f, 0.28f, 0.3f), 0.06f, tunic, "Sleeve");
                SkinKit.Limb(r.Vis, fore, fore, SkinKit.Taper(0.05f, 0.053f, 0.036f, 0.30f, 0.25f, 0.03f), 0.05f, skin, "Forearm");
                Transform wrist; Transform[] fingers;
                Hand(fore, skin, out wrist, out fingers);
                if (arm == r.ArmL) { r.WristL = wrist; r.FingersL = fingers; }
                else { r.WristR = wrist; r.FingersR = fingers; }
            }
        }

        /// Palm on a wrist pivot, four fingers with a knuckle and a middle joint each, and a thumb: the joints the
        /// pose tables turn when a hand opens or closes. The rest pose is an open, slightly cupped hand.
        static void Hand(Transform fore, Material skin, out Transform wrist, out Transform[] fingers)
        {
            wrist = new GameObject("Wrist").transform;
            wrist.SetParent(fore, false);
            wrist.localPosition = new Vector3(0f, -0.30f, 0.005f);
            M(wrist, MeshKit.RoundedBox(new Vector3(0.075f, 0.09f, 0.03f), 0.012f, 3), skin, new Vector3(0f, -0.035f, 0.006f), Vector3.zero, Vector3.one);   // palm
            // 4 fingers x (knuckle + tip) + thumb = 9 joints
            fingers = new Transform[9];
            for (int i = 0; i < 4; i++)
            {
                var a = new GameObject("Finger" + i).transform;
                a.SetParent(wrist, false);
                a.localPosition = new Vector3(-0.027f + i * 0.018f, -0.078f, 0.008f);
                a.localRotation = Quaternion.Euler(-6f, 0f, 0f);
                M(a, MeshKit.TaperedCapsule(0.0095f, 0.008f, 0.028f, 6, 1), skin, new Vector3(0f, -0.013f, 0f), Vector3.zero, Vector3.one);
                var b = new GameObject("FingerTip" + i).transform;
                b.SetParent(a, false);
                b.localPosition = new Vector3(0f, -0.028f, 0f);
                M(b, MeshKit.TaperedCapsule(0.0082f, 0.0065f, 0.024f, 6, 1), skin, new Vector3(0f, -0.012f, 0f), Vector3.zero, Vector3.one);
                fingers[i * 2] = a;
                fingers[i * 2 + 1] = b;
            }
            var th = new GameObject("Thumb").transform;
            th.SetParent(wrist, false);
            th.localPosition = new Vector3(0.042f, -0.048f, 0.016f);
            th.localRotation = Quaternion.Euler(0f, 0f, 42f);
            M(th, MeshKit.TaperedCapsule(0.011f, 0.008f, 0.042f, 6, 1), skin, new Vector3(0f, -0.020f, 0f), Vector3.zero, Vector3.one);
            fingers[8] = th;
        }

        // ================================================================== iron (forge-born)

        public static void IronBody(Rig r, Color accent)
        {
            var iron = Art.Metal(new Color(0.30f, 0.31f, 0.34f), 0.85f, 0.55f);
            var dark = Art.Metal(new Color(0.16f, 0.16f, 0.18f), 0.8f, 0.4f);
            var plate = Art.Metal(accent, 0.7f, 0.6f);
            var ember = Art.Mat(new Color(1f, 0.52f, 0.14f), 2.2f, 0.9f);

            // torso: chest plate over a ribbed abdomen, ember core, back vents
            M(r.Torso, MeshKit.RoundedBox(new Vector3(0.40f, 0.26f, 0.25f), 0.07f, 4), plate, new Vector3(0, 0.12f, 0), Vector3.zero, Vector3.one);
            for (int i = 0; i < 3; i++) M(r.Torso, MeshKit.Lathe(Egg(0.112f, 0f, 0.125f, 0.015f, 0.125f, 0.05f, 0.112f, 0.065f), 14, 1f, "Rib"), i % 2 == 0 ? iron : dark, new Vector3(0, -0.245f + i * 0.06f, 0), Vector3.zero, new Vector3(1f, 1f, 0.8f));
            M(r.Torso, MeshKit.Lathe(Egg(0.001f, 0f, 0.04f, 0.008f, 0.05f, 0.02f, 0.001f, 0.03f), 14, 1f, "Core"), ember, new Vector3(0, 0.12f, 0.122f), new Vector3(90, 0, 0), Vector3.one);
            M(r.Torso, MeshKit.Torus(0.05f, 0.01f, 16, 6), dark, new Vector3(0, 0.12f, 0.126f), new Vector3(90, 0, 0), Vector3.one);
            for (int i = 0; i < 3; i++) M(r.Torso, MeshKit.RoundedBox(new Vector3(0.22f, 0.012f, 0.01f), 0.004f, 2), ember, new Vector3(0, 0.05f + i * 0.045f, -0.128f), Vector3.zero, Vector3.one);
            // neck rings
            for (int i = 0; i < 3; i++) M(r.Torso, MeshKit.Torus(0.045f, 0.012f, 12, 5), i == 1 ? ember : dark, new Vector3(0, 0.27f + i * 0.03f, 0), Vector3.zero, Vector3.one);
            // pelvis block and hip joints
            M(r.Pelvis, MeshKit.RoundedBox(new Vector3(0.34f, 0.2f, 0.22f), 0.06f, 3), dark, Vector3.zero, Vector3.zero, Vector3.one);
            M(r.Pelvis, MeshKit.RoundedBox(new Vector3(0.12f, 0.12f, 0.02f), 0.02f, 2), plate, new Vector3(0, -0.02f, 0.115f), Vector3.zero, Vector3.one);
            // shoulders: spherical joint + pauldron
            foreach (var a in new[] { r.ArmL, r.ArmR })
            {
                float s = a == r.ArmL ? -1f : 1f;
                M(a, MeshKit.Lathe(Egg(0.001f, -0.07f, 0.06f, -0.04f, 0.075f, 0.01f, 0.05f, 0.06f, 0.001f, 0.075f), 14, 1f, "Joint"), dark, Vector3.zero, Vector3.zero, Vector3.one);
                M(a, MeshKit.Dome(0.1f, 0.075f), plate, new Vector3(s * 0.035f, 0.02f, 0f), new Vector3(0, 0, s * 18f), Vector3.one);
                M(a, MeshKit.TaperedCapsule(0.052f, 0.046f, 0.27f, 10, 2), iron, Vector3.zero, Vector3.zero, Vector3.one);
                for (int i = 0; i < 2; i++) M(a, MeshKit.Torus(0.052f - i * 0.003f, 0.008f, 12, 5), dark, new Vector3(0, -0.07f - i * 0.08f, 0), Vector3.zero, Vector3.one);
                var fore = a.Find("Fore");
                M(fore, MeshKit.Lathe(Egg(0.001f, 0.03f, 0.042f, 0.015f, 0.04f, 0f), 12, 1f, "Elbow"), dark, Vector3.zero, Vector3.zero, Vector3.one);
                M(fore, MeshKit.TaperedCapsule(0.046f, 0.04f, 0.24f, 10, 2), iron, Vector3.zero, Vector3.zero, Vector3.one);
                M(fore, MeshKit.RoundedBox(new Vector3(0.1f, 0.14f, 0.1f), 0.03f, 3), plate, new Vector3(0, -0.15f, 0), Vector3.zero, Vector3.one);   // bracer
                ClawHand(fore, dark, iron, ember);
            }
            // legs: thigh, knee, greave, wide foot
            foreach (var leg in new[] { r.LegL, r.LegR })
            {
                M(leg, MeshKit.Lathe(Egg(0.001f, 0.05f, 0.085f, 0.02f, 0.1f, 0f), 12, 1f, "Hip"), dark, Vector3.zero, Vector3.zero, Vector3.one);
                M(leg, MeshKit.TaperedCapsule(0.088f, 0.066f, 0.43f, 10, 2), iron, Vector3.zero, Vector3.zero, Vector3.one);
                for (int i = 0; i < 3; i++) M(leg, MeshKit.Torus(0.082f - i * 0.006f, 0.009f, 12, 5), dark, new Vector3(0, -0.1f - i * 0.11f, 0), Vector3.zero, Vector3.one);
                var shin = leg.Find("Shin");
                M(shin, MeshKit.Lathe(Egg(0.001f, 0.05f, 0.075f, 0.02f, 0.085f, -0.02f, 0.001f, -0.06f), 12, 1f, "Knee"), dark, new Vector3(0, 0.02f, 0.01f), Vector3.zero, Vector3.one);
                M(shin, MeshKit.TaperedCapsule(0.062f, 0.048f, 0.34f, 10, 2), iron, Vector3.zero, Vector3.zero, Vector3.one);
                M(shin, MeshKit.RoundedBox(new Vector3(0.12f, 0.24f, 0.08f), 0.03f, 3), plate, new Vector3(0, -0.17f, 0.045f), Vector3.zero, Vector3.one);   // greave
                M(shin, MeshKit.RoundedBox(new Vector3(0.12f, 0.07f, 0.26f), 0.03f, 3), dark, new Vector3(0, -0.395f, 0.06f), Vector3.zero, Vector3.one);
                M(shin, MeshKit.RoundedBox(new Vector3(0.1f, 0.03f, 0.08f), 0.012f, 2), ember, new Vector3(0, -0.372f, 0.14f), Vector3.zero, Vector3.one);
            }
            // head: boxy visor face, ember slit, cheek plates, hornbill-casque crest, antenna
            var head = r.Head;
            M(head, MeshKit.RoundedBox(new Vector3(0.20f, 0.23f, 0.22f), 0.05f, 4), iron, new Vector3(0, -0.005f, 0), Vector3.zero, Vector3.one);
            M(head, MeshKit.RoundedBox(new Vector3(0.17f, 0.05f, 0.03f), 0.012f, 3), Art.Mat(new Color(0.05f, 0.05f, 0.06f), 0f, 0.9f), new Vector3(0, 0.025f, 0.108f), Vector3.zero, Vector3.one);
            M(head, MeshKit.RoundedBox(new Vector3(0.14f, 0.022f, 0.02f), 0.008f, 2), ember, new Vector3(0, 0.025f, 0.118f), Vector3.zero, Vector3.one);
            for (int i = 0; i < 4; i++) M(head, MeshKit.RoundedBox(new Vector3(0.012f, 0.05f, 0.012f), 0.004f, 2), dark, new Vector3(-0.036f + i * 0.024f, -0.075f, 0.112f), Vector3.zero, Vector3.one);   // mouth grille
            foreach (int s in new[] { -1, 1 })
            {
                M(head, MeshKit.RoundedBox(new Vector3(0.03f, 0.13f, 0.14f), 0.012f, 3), plate, new Vector3(s * 0.105f, -0.02f, 0f), Vector3.zero, Vector3.one);
                M(head, MeshKit.Lathe(Egg(0.001f, 0f, 0.02f, 0.01f, 0.001f, 0.025f), 8, 1f, "Bolt"), ember, new Vector3(s * 0.123f, -0.02f, 0f), new Vector3(0, 0, -s * 90f), Vector3.one);
            }
            M(head, MeshKit.CurvedBlade(0.26f, 0.06f, 0.3f, 0.5f), plate, new Vector3(0, 0.11f, 0.08f), new Vector3(-10f, 0, 0), new Vector3(0.4f, 1f, 1f));
            M(head, MeshKit.TaperedCapsule(0.007f, 0.004f, 0.16f, 6, 1), dark, new Vector3(0.08f, 0.19f, -0.05f), new Vector3(0, 0, -8f), Vector3.one);
        }

        static void ClawHand(Transform fore, Material dark, Material iron, Material ember)
        {
            M(fore, MeshKit.RoundedBox(new Vector3(0.08f, 0.08f, 0.045f), 0.015f, 3), dark, new Vector3(0, -0.325f, 0.01f), Vector3.zero, Vector3.one);
            for (int i = 0; i < 3; i++) M(fore, MeshKit.TaperedCapsule(0.013f, 0.007f, 0.07f, 6, 1), iron, new Vector3(-0.025f + i * 0.025f, -0.365f, 0.015f), new Vector3(-10f, 0, 0), Vector3.one);
            M(fore, MeshKit.TaperedCapsule(0.014f, 0.007f, 0.055f, 6, 1), iron, new Vector3(0.05f, -0.33f, 0.02f), new Vector3(0, 0, 42f), Vector3.one);
            M(fore, MeshKit.RoundedBox(new Vector3(0.05f, 0.012f, 0.012f), 0.004f, 2), ember, new Vector3(0, -0.31f, 0.036f), Vector3.zero, Vector3.one);
        }
    }
}
