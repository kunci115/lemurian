using System.Collections.Generic;
using UnityEngine;

namespace Lemurian
{
    /// The Lv 1-5 starter dress of both peoples, cut to the body instead of boxed around it (owner: "design bajunya dirombak").
    /// Family 0 = Kutai (Garudhar): bark cloth, rattan, hornbill bands, red cords. Family 1 = Tarumanagara (Atlantean): undyed linen, indigo, bronze.
    /// Pieces are children of the body pivots (see VrmBody.Fit for the per-part scales), so they ride the bones rigidly; nothing crosses a joint.
    public static class Attire
    {
        static readonly Color Bark = new Color(0.46f, 0.31f, 0.18f), Rattan = new Color(0.74f, 0.60f, 0.34f), Crimson = new Color(0.62f, 0.10f, 0.10f);
        static readonly Color Linen = new Color(0.86f, 0.80f, 0.66f), Indigo = new Color(0.14f, 0.20f, 0.42f), Bronze = new Color(0.64f, 0.44f, 0.22f);
        static readonly Color Hide = new Color(0.36f, 0.24f, 0.15f), Red = new Color(0.72f, 0.09f, 0.09f), White = new Color(0.94f, 0.93f, 0.89f), Black = new Color(0.07f, 0.07f, 0.08f);
        static readonly Color Cream = new Color(0.93f, 0.88f, 0.76f);

        static Color Dark(Color c, float k) { return new Color(c.r * k, c.g * k, c.b * k, 1f); }
        static Material Cloth(Color c) { return Art.Mat(c, 0f, 0.22f); }
        static Material Met(Color c) { return Art.Metal(c, 0.6f, 0.8f); }
        static GameObject Mk(Transform p, Mesh m, Material mat, Vector3 pos, Vector3 euler = default) { return Armor.Mk(p, m, mat, pos, euler, 1f); }
        static GameObject Flat(GameObject g, float z) { g.transform.localScale = new Vector3(1f, 1f, z); return g; }
        // Materials: fine weaves (tiling = repeats per metre), so cloth reads as cloth at arm's length.
        static Material LinenM { get { return Fabric.Mat(Fabric.Weave(Linen, Dark(Linen, 0.86f)), Color.white, 0.12f, 0f, 7f); } }
        static Material IndigoM { get { return Fabric.Mat(Fabric.Weave(Indigo, Dark(Indigo, 0.78f)), Color.white, 0.15f, 0f, 7f); } }
        static Material BarkM { get { return Fabric.Mat(Fabric.Bark(Bark), Color.white, 0.1f, 0f, 3f); } }
        static Material RattanM { get { return Fabric.Mat(Fabric.Rattan(Rattan, Dark(Rattan, 0.7f)), Color.white, 0.2f, 0f, 5f); } }
        static Material HideM { get { return Fabric.Mat(Fabric.Weave(Hide, Dark(Hide, 0.93f)), Color.white, 0.22f, 0f, 12f); } }

        /// Set by VrmBody while a woman's body is dressed: sashes, belts and the kain are cut to her figure.
        public static bool Female;

        /// Selempang: a sash from the right shoulder across the chest to the left hip, and the same over the back (a tilted elliptical ring).
        static void Sash(Transform torso, Material m, float R = 0.225f, float tube = 0.016f)
        {
            if (Female) R *= 0.9f;
            var g = Mk(torso, MeshKit.Torus(R, tube, 36, 8), m, new Vector3(0, 0.0f, 0), new Vector3(0, 0, 50f));
            g.transform.localScale = new Vector3(1f / Mathf.Cos(50f * Mathf.Deg2Rad), 1f, Female ? 0.84f : 0.78f);
        }
        static float BeltR { get { return Female ? 0.19f : 0.222f; } }
        static float FrontZ(float male) { return Female ? male + 0.022f : male; }
        static float KainH { get { return Female ? 0.16f : 0.2f; } }

        static void ShoulderCaps(Transform armL, Transform armR, Material cap, Material edge)
        {
            foreach (var arm in new[] { armL, armR })
            {
                Mk(arm, MeshKit.Dome(0.088f, 0.062f, 16, 6), cap, new Vector3(0, 0.03f, 0));
                Mk(arm, MeshKit.Torus(0.086f, 0.009f, 18, 6), edge, new Vector3(0, 0.028f, 0));
            }
        }

        // ================================================================== SHELLS (cut from the body mesh)

        static readonly Color[] HornbillBands = { new Color(0.72f, 0.09f, 0.09f), new Color(0.07f, 0.07f, 0.08f), new Color(0.94f, 0.93f, 0.89f), new Color(0.07f, 0.07f, 0.08f), new Color(0.72f, 0.09f, 0.09f) };

        /// The baju, its bands and the leggings as second skins of the body. `upperFam`/`lowerFam` < 0 = nothing worn there.
        public static void Shells(GlbModel m, int upperFam, int lowerFam, bool female, int glovesFam = -1, int bootsFam = -1)
        {
            ShellsTech(m, upperFam, lowerFam, glovesFam, bootsFam);
            float hipsY = Shell.BoneY(m, "hips", 1.0f), neckY = Shell.BoneY(m, "neck", 1.42f), kneeY = Shell.BoneY(m, "leftLowerLeg", 0.56f), ankleY = Shell.BoneY(m, "leftFoot", 0.08f);
            float hem = hipsY - 0.01f, collar = neckY + 0.015f;
            if (upperFam == 0 || upperFam == 1)
            {
                var cloth = upperFam == 1 ? LinenM : BarkM;
                // the chest blends into the upper-arm bones on VRoid bodies, so only vertices that are mostly arm are left out (the caps cover the arm holes)
                System.Func<Shell.V, bool> trunk = v => v.Pos.y >= hem && v.Pos.y <= collar && (v.Of(Shell.Part.Trunk) + v.Of(Shell.Part.Hips) + v.Of(Shell.Part.Neck) + v.Of(Shell.Part.Shoulder)) >= 0.4f && v.Of(Shell.Part.UpperArm) < 0.55f;
                Shell.Build(m, "Baju", cloth, 0.008f, trunk);
                // hem band (tumpal) and, for Kutai, the hornbill bands across the chest: thin strips of the same skin, a little further out
                float bandH = 0.045f;
                var hemMat = Fabric.Mat(upperFam == 1 ? Fabric.Tumpal(new Color(0.14f, 0.20f, 0.42f), new Color(0.93f, 0.88f, 0.76f)) : Fabric.Tumpal(new Color(0.72f, 0.09f, 0.09f), new Color(0.07f, 0.07f, 0.08f)), Color.white, 0.15f, 0f, 1f / bandH);
                Shell.Build(m, "Hem", hemMat, 0.011f, v => trunk(v) && v.Pos.y <= hem + bandH, hem);
                if (upperFam == 0)
                {
                    float y0 = hipsY + 0.22f, h = 0.03f;
                    for (int i = 0; i < HornbillBands.Length; i++)
                    {
                        float a = y0 + i * h, b = a + h;
                        Shell.Build(m, "Band" + i, Art.Mat(HornbillBands[i], 0f, 0.22f), 0.011f, v => trunk(v) && v.Pos.y >= a && v.Pos.y < b);
                    }
                }
            }
            if (lowerFam == 0 || lowerFam == 1)
            {
                var leg = lowerFam == 1 ? IndigoM : HideM;
                Shell.Build(m, "Leggings", leg, 0.007f, v => (v.Pos.y >= ankleY + 0.03f && (v.Of(Shell.Part.UpperLeg) + v.Of(Shell.Part.LowerLeg)) >= 0.5f) || (v.Pos.y < hipsY + 0.03f && v.Of(Shell.Part.Hips) >= 0.5f && v.Of(Shell.Part.Trunk) < 0.3f));
            }
        }

        /// Sets 2-5: the body regions are replaced by plate shells (body-region replacement) with generated alloy / carbon sheets and glowing seams.
        static void ShellsTech(GlbModel m, int upperFam, int lowerFam, int glovesFam, int bootsFam)
        {
            float hipsY = Shell.BoneY(m, "hips", 1.0f), neckY = Shell.BoneY(m, "neck", 1.42f), kneeY = Shell.BoneY(m, "leftLowerLeg", 0.56f), ankleY = Shell.BoneY(m, "leftFoot", 0.08f);
            var made = new List<Renderer>(); Color glow = Color.white; float power = 2.2f;
            void Add(int fam, string name, float th, System.Func<Shell.V, bool> keep, bool alongX = false)
            {
                var mat = Plate.For(fam, alongX ? 2f : 3f, alongX ? 3f : 3f);
                foreach (var r in Shell.Build(m, name, mat, th, keep, 0f, alongX)) { made.Add(r); var ov = Plate.Overlay(mat); if (ov != null) r.sharedMaterials = new[] { mat, ov }; }
                glow = ArmorTech.GlowColor(fam); power = 2.5f + Mathf.Clamp(fam / 2, 0, 9) * 0.13f;
            }
            if (upperFam >= 2)
                Add(upperFam, "Plate", 0.016f, v => v.Pos.y >= hipsY - 0.01f && v.Pos.y <= neckY + 0.015f && (v.Of(Shell.Part.Trunk) + v.Of(Shell.Part.Hips) + v.Of(Shell.Part.Neck) + v.Of(Shell.Part.Shoulder)) >= 0.4f && v.Of(Shell.Part.UpperArm) < 0.55f);
            if (lowerFam >= 2)
                Add(lowerFam, "Greave", 0.013f, v => (v.Pos.y >= ankleY + 0.04f && (v.Of(Shell.Part.UpperLeg) + v.Of(Shell.Part.LowerLeg)) >= 0.5f && (v.Pos.y > kneeY * 0.7f || lowerFam < 0)) || (v.Pos.y < hipsY + 0.03f && v.Of(Shell.Part.Hips) >= 0.5f && v.Of(Shell.Part.Trunk) < 0.3f));
            if (glovesFam >= 2)
                Add(glovesFam, "Gauntlet", 0.011f, v => (v.Of(Shell.Part.LowerArm) + v.Of(Shell.Part.Hand)) >= 0.6f, true);
            if (bootsFam >= 2)
                Add(bootsFam, "Sabaton", 0.011f, v => (v.Of(Shell.Part.Foot) >= 0.5f) || (v.Of(Shell.Part.LowerLeg) >= 0.5f && v.Pos.y < kneeY * 0.62f));
            if (made.Count > 0) { var sp = m.Root.AddComponent<SeamPulse>(); sp.Targets = made.ToArray(); sp.Glow = glow; sp.Base = power; }
        }

        // ================================================================== UPPER

        public static void Upper(Transform torso, Transform armL, Transform armR, int fam)
        {
            if (fam == 1)
            {
                // Tarumanagara: linen baju, indigo collar and placket with bronze buttons, indigo selempang with a bronze clasp, woven belt with a bronze plate.
                Flat(Mk(torso, MeshKit.Lathe(new[] { new Vector2(0.088f, 0.27f), new Vector2(0.1f, 0.295f), new Vector2(0.096f, 0.315f) }, 20, 1f, "Collar"), IndigoM, Vector3.zero), 0.82f);
                Mk(torso, MeshKit.RoundedBox(new Vector3(0.05f, 0.27f, 0.012f), 0.004f, 2), IndigoM, new Vector3(0, 0.13f, FrontZ(0.158f)));
                for (int i = 0; i < 3; i++) Mk(torso, MeshKit.Lathe(new[] { new Vector2(0f, 0f), new Vector2(0.011f, 0.003f), new Vector2(0.012f, 0.008f), new Vector2(0f, 0.011f) }, 12, 1f, "Button"), Met(Bronze), new Vector3(0, 0.22f - i * 0.085f, FrontZ(0.165f)), new Vector3(90, 0, 0));
                Sash(torso, IndigoM);
                Mk(torso, MeshKit.Lathe(new[] { new Vector2(0f, 0f), new Vector2(0.024f, 0.004f), new Vector2(0.026f, 0.012f), new Vector2(0.012f, 0.02f), new Vector2(0f, 0.024f) }, 14, 1f, "Clasp"), Met(Bronze), new Vector3(0.205f, 0.245f, 0.0f), new Vector3(0, 0, -50f));
                Flat(Mk(torso, MeshKit.Torus(BeltR, 0.021f, 30, 8), HideM, new Vector3(0, -0.215f, 0)), 0.8f);
                Mk(torso, MeshKit.RoundedBox(new Vector3(0.075f, 0.052f, 0.016f), 0.006f, 3), Met(Bronze), new Vector3(0, -0.215f, FrontZ(0.181f)));
                Mk(torso, MeshKit.RoundedBox(new Vector3(0.03f, 0.03f, 0.006f), 0.003f, 2), Met(Dark(Bronze, 0.7f)), new Vector3(0, -0.215f, FrontZ(0.191f)));
                ShoulderCaps(armL, armR, LinenM, IndigoM);
                return;
            }
            // Kutai: bark-cloth baju, hornbill bands (red, black, white) across the chest, bead necklace, red sash belt with a knot, rattan shoulder caps.
            Flat(Mk(torso, MeshKit.Lathe(new[] { new Vector2(0.088f, 0.27f), new Vector2(0.098f, 0.295f), new Vector2(0.094f, 0.312f) }, 20, 1f, "Collar"), Cloth(Red), Vector3.zero), 0.82f);
            for (int i = 0; i < 11; i++)
            {
                float t = i / 10f; float ang = Mathf.Lerp(-0.95f, 0.95f, t);
                var c = i % 3 == 0 ? Red : i % 3 == 1 ? Black : White;
                Mk(torso, MeshKit.Lathe(new[] { new Vector2(0f, -0.014f), new Vector2(0.013f, -0.006f), new Vector2(0.013f, 0.006f), new Vector2(0f, 0.014f) }, 10, 1f, "Bead"), Cloth(c), new Vector3(Mathf.Sin(ang) * 0.16f, 0.235f - Mathf.Cos(ang) * 0.09f + 0.06f, FrontZ(0.165f) - Mathf.Abs(Mathf.Sin(ang)) * 0.02f));
            }
            Flat(Mk(torso, MeshKit.Torus(BeltR, 0.024f, 30, 8), Cloth(Crimson), new Vector3(0, -0.215f, 0)), 0.8f);
            Mk(torso, MeshKit.Lathe(new[] { new Vector2(0f, -0.03f), new Vector2(0.03f, -0.012f), new Vector2(0.03f, 0.012f), new Vector2(0f, 0.03f) }, 12, 1f, "Knot"), Cloth(Crimson), new Vector3(-BeltR + 0.03f, -0.215f, 0.06f));
            Mk(torso, MeshKit.TaperedCapsule(0.016f, 0.008f, 0.14f, 8, 3), Cloth(Crimson), new Vector3(-0.19f, -0.22f, 0.05f), new Vector3(0, 0, -18f));
            ShoulderCaps(armL, armR, RattanM, Cloth(Red));
        }

        // ================================================================== LOWER

        public static void Lower(Transform pelvis, Transform legL, Transform legR, Transform shinL, Transform shinR, int fam)
        {
            // Fitted leggings on each leg (so nothing clips when the legs swing), a short wrapped kain over the hips with a tumpal hem.
            Material leg = fam == 1 ? IndigoM : HideM, kain = fam == 1 ? LinenM : BarkM;
            var hem = Fabric.Mat(fam == 1 ? Fabric.Tumpal(Indigo, Cream) : Fabric.Tumpal(Red, Black), Color.white, 0.15f, 0f, 22f);
            float kh = KainH, kr = Female ? 0.205f : 0.215f;
            var kainG = Mk(pelvis, MeshKit.Skirt(kr, kr + 0.03f, kh, 26, 0.008f, 9), kain, new Vector3(0, 0.08f, 0));
            kainG.AddComponent<ClothSway>();
            Flat(kainG, Female ? 0.84f : 0.8f);
            // The tumpal hem band rides the same wave (All), or the skirt drifts out from under its own border.
            var hemG = Mk(pelvis, MeshKit.Lathe(new[] { new Vector2(kr + 0.04f, -kh + 0.03f), new Vector2(kr + 0.032f, -kh + 0.08f) }, 26, 1f, "KainHem"), hem, new Vector3(0, 0.08f, 0));
            hemG.AddComponent<ClothSway>().All = true;
            Flat(hemG, Female ? 0.84f : 0.8f);
            // the wrap's overlapping edge at the left hip
            var kainTail = Mk(pelvis, MeshKit.RoundedBox(new Vector3(0.012f, kh + 0.06f, 0.05f), 0.004f, 2), kain, new Vector3(-kr + 0.025f, 0.08f - kh * 0.5f, 0.07f), new Vector3(0, 20f, 0));
            kainTail.AddComponent<Drape>(); // the side panel hangs below the wrap and swings under its own weight
            if (fam == 0) Flat(Mk(pelvis, MeshKit.Torus(0.21f, 0.012f, 26, 6), Cloth(Red), new Vector3(0, 0.09f, 0)), 0.8f);
        }

        // ================================================================== GLOVES (forearm pivot)

        public static void Gloves(Transform fore, int fam)
        {
            if (fam == 1)
            {
                // cord wraps over a linen sleeve-end
                Mk(fore, MeshKit.TaperedCapsule(0.058f, 0.05f, 0.1f, 14, 3), LinenM, new Vector3(0, -0.05f, 0));
                for (int i = 0; i < 4; i++) Mk(fore, MeshKit.Torus(0.057f - i * 0.002f, 0.007f, 16, 6), Cloth(Indigo), new Vector3(0, -0.07f - i * 0.028f, 0));
                Mk(fore, MeshKit.Lathe(new[] { new Vector2(0f, 0f), new Vector2(0.01f, 0.003f), new Vector2(0f, 0.008f) }, 10, 1f, "Stud"), Met(Bronze), new Vector3(0, -0.1f, 0.057f), new Vector3(90, 0, 0));
                return;
            }
            // rattan vambrace with red cord ends
            Mk(fore, MeshKit.TaperedCapsule(0.062f, 0.052f, 0.15f, 14, 3), RattanM, new Vector3(0, -0.03f, 0));
            Mk(fore, MeshKit.Torus(0.061f, 0.008f, 16, 6), Cloth(Red), new Vector3(0, -0.035f, 0));
            Mk(fore, MeshKit.Torus(0.052f, 0.008f, 16, 6), Cloth(Red), new Vector3(0, -0.17f, 0));
        }

        // ================================================================== BOOTS (shin pivot; foot at y = -0.40)

        public static void Boots(Transform shin, int fam)
        {
            Color strap = fam == 1 ? Hide : Crimson; Material sole = Cloth(fam == 1 ? Dark(Hide, 0.8f) : Dark(Bark, 0.7f));
            // thin sandal: sole, a toe strap and two ankle straps
            Mk(shin, MeshKit.RoundedBox(new Vector3(0.1f, 0.016f, 0.25f), 0.006f, 3), sole, new Vector3(0, -0.405f, 0.055f));
            Mk(shin, MeshKit.RoundedBox(new Vector3(0.095f, 0.01f, 0.03f), 0.004f, 2), Cloth(strap), new Vector3(0, -0.385f, 0.12f), new Vector3(-35f, 0, 0));
            for (int i = 0; i < 2; i++) Mk(shin, MeshKit.Torus(0.05f, 0.006f, 14, 5), Cloth(strap), new Vector3(0, -0.31f - i * 0.045f, 0));
            Mk(shin, MeshKit.RoundedBox(new Vector3(0.012f, 0.06f, 0.012f), 0.004f, 2), Cloth(strap), new Vector3(0, -0.36f, 0.05f), new Vector3(20f, 0, 0));
        }
    }
}
