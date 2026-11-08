using UnityEngine;

namespace Lemurian
{
    /// Modular armor, one builder per equipment slot. Every kingdom family has its own silhouette and palette
    /// (docs/design/attire-research.md): Kutai 0, Tarumanagara 1, Singasari 2, Sriwijaya 3, Gowa 4, Majapahit 5.
    public static class Armor
    {
        // ---- palettes
        static readonly Color Bark = new Color(0.46f, 0.31f, 0.18f), Rattan = new Color(0.74f, 0.60f, 0.34f), Crimson = new Color(0.62f, 0.10f, 0.10f);
        static readonly Color Linen = new Color(0.82f, 0.76f, 0.62f), Indigo = new Color(0.13f, 0.19f, 0.40f), Bronze = new Color(0.64f, 0.44f, 0.22f);
        static readonly Color Hide = new Color(0.42f, 0.28f, 0.17f), Shell = new Color(0.90f, 0.87f, 0.80f), BrassDull = new Color(0.62f, 0.52f, 0.28f);
        static readonly Color DeepBlue = new Color(0.08f, 0.16f, 0.38f), Brass = new Color(0.76f, 0.58f, 0.22f), Gold = new Color(0.96f, 0.79f, 0.30f);
        static readonly Color Steel = new Color(0.58f, 0.61f, 0.66f), Copper = new Color(0.66f, 0.38f, 0.22f), Silk = new Color(0.58f, 0.08f, 0.14f);
        static readonly Color Red = new Color(0.72f, 0.09f, 0.09f), White = new Color(0.94f, 0.93f, 0.89f), Black = new Color(0.07f, 0.07f, 0.08f);

        static Material Cloth(Color c) { return Art.Mat(c, 0f, 0.25f); }
        static Material Met(Color c) { return Art.Metal(c, 0.6f, 0.8f); }
        static Material Gilt(Color c) { return Art.Metal(c, 0.75f, 0.95f); }

        public static GameObject Mk(Transform parent, Mesh mesh, Material mat, Vector3 pos, Vector3 euler = default, float scale = 1f)
        {
            var g = new GameObject(mesh.name);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localEulerAngles = euler;
            g.transform.localScale = Vector3.one * scale;
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            g.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return g;
        }

        /// A hanging garment piece: Mk plus the hem drift, so a standing NPC's kain is not a cone of stone.
        static GameObject MkCloth(Transform parent, Mesh mesh, Material mat, Vector3 pos)
        {
            var g = Mk(parent, mesh, mat, pos);
            g.AddComponent<ClothSway>();
            return g;
        }

        static Mesh Ball(float rx, float ry, float rz) { return MeshKit.Lathe(SphereProfile(rx, ry, rz), 14, 1f, "Ball"); }

        static Vector2[] SphereProfile(float rx, float ry, float rz)
        {
            var p = new Vector2[9];
            for (int i = 0; i < 9; i++) { float a = -Mathf.PI * 0.5f + i / 8f * Mathf.PI; p[i] = new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry); }
            return p;
        }

        static void Studs(Transform parent, Material m, int count, float radius, float y, float size, float zSquash = 1f)
        {
            var mesh = Ball(size, size, size);
            for (int i = 0; i < count; i++)
            {
                float a = i / (float)count * Mathf.PI * 2f;
                Mk(parent, mesh, m, new Vector3(Mathf.Cos(a) * radius, y, Mathf.Sin(a) * radius * zSquash));
            }
        }

        // ================================================================== HEAD (anchor: head centre)

        public static void Head(Transform head, int fam)
        {
            if (ArmorTech.On && fam >= 2) { ArmorTech.Head(head, fam); return; }
            switch (fam)
            {
                case 0: // Kutai: plaited rattan helm, red-wrapped rim, hornbill feathers fanned at the back
                    Mk(head, MeshKit.Dome(0.138f, 0.115f), Fabric.Mat(Fabric.Rattan(Rattan, Bark), Color.white, 0.2f), new Vector3(0, 0.025f, 0));
                    Mk(head, MeshKit.Torus(0.134f, 0.015f), Cloth(Red), new Vector3(0, 0.035f, 0));
                    for (int k = -2; k <= 2; k++)
                        Mk(head, MeshKit.CurvedBlade(0.36f, 0.045f, 0.35f, 0.4f), Cloth(Mathf.Abs(k) % 2 == 0 ? Black : White), new Vector3(k * 0.035f, 0.09f, -0.10f), new Vector3(-62f, 0, k * 16f));
                    break;
                case 1: // Tarumanagara: iket headcloth with a knotted tail
                    // The cloth was 9 cm tall, so its crown sat below the skull and left a bald patch of scalp
                    // above the band; it now covers the crown like the helms beside it.
                    Mk(head, MeshKit.Dome(0.132f, 0.118f), Fabric.Mat(Fabric.Weave(Indigo, Dark(Indigo, 0.7f)), Color.white), new Vector3(0, 0.030f, 0));
                    Mk(head, MeshKit.Torus(0.127f, 0.013f), Met(Bronze), new Vector3(0, 0.045f, 0));
                    var iketTail = Mk(head, MeshKit.TaperedCapsule(0.026f, 0.012f, 0.16f), Cloth(Indigo), new Vector3(0.03f, 0.05f, -0.13f), new Vector3(20f, 0, 8f));
                    iketTail.AddComponent<Drape>(); // the knotted tail hangs free of the band, so it should lilt
                    Mk(head, Ball(0.03f, 0.03f, 0.03f), Cloth(Indigo), new Vector3(0, 0.055f, 0.125f));
                    break;
                case 2: // Singasari: scale-lined helm with shell-disc studs and a nape guard
                    Mk(head, MeshKit.Dome(0.138f, 0.12f), Met(BrassDull), new Vector3(0, 0.025f, 0));
                    Mk(head, MeshKit.ScaleSheet(-0.10f, 0.04f, 0.128f, 0.134f, 0.13f, 0.135f, 14, 3, 0.012f, 2.2f), Met(Hide), Vector3.zero);
                    Studs(head, Cloth(Shell), 12, 0.136f, 0.06f, 0.012f);
                    Mk(head, MeshKit.Torus(0.04f, 0.01f, 10, 6), Met(Brass), new Vector3(0, 0.14f, 0), new Vector3(90, 0, 0));
                    break;
                case 3: // Sriwijaya: gilded pointed helm with brass cheek flaps
                    Mk(head, MeshKit.Lathe(new[] { new Vector2(0.14f, -0.01f), new Vector2(0.138f, 0.05f), new Vector2(0.105f, 0.12f), new Vector2(0.055f, 0.18f), new Vector2(0.012f, 0.23f), new Vector2(0f, 0.245f) }, 18), Gilt(Brass), new Vector3(0, 0.02f, 0));
                    Mk(head, MeshKit.Torus(0.137f, 0.012f), Gilt(Gold), new Vector3(0, 0.025f, 0));
                    for (int s = -1; s <= 1; s += 2) Mk(head, MeshKit.RoundedBox(new Vector3(0.03f, 0.13f, 0.09f), 0.012f, 3), Met(Brass), new Vector3(s * 0.125f, -0.05f, 0.02f));
                    break;
                case 4: // Gowa: mail coif
                    Mk(head, MeshKit.Dome(0.138f, 0.115f), Fabric.Mat(Fabric.Chain(Steel), Color.white, 0.45f, 0.7f, 2f), new Vector3(0, 0.025f, 0));
                    Mk(head, MeshKit.Lathe(new[] { new Vector2(0.15f, -0.18f), new Vector2(0.14f, -0.10f), new Vector2(0.134f, 0.0f) }, 16), Fabric.Mat(Fabric.Chain(Steel), Color.white, 0.45f, 0.7f, 2f), new Vector3(0, 0, -0.01f));
                    Mk(head, MeshKit.Torus(0.136f, 0.01f), Met(Copper), new Vector3(0, 0.03f, 0));
                    break;
                default: // Majapahit: tiered crown-helm with a red gem and gold side wings
                    Mk(head, MeshKit.Lathe(new[] { new Vector2(0.14f, -0.01f), new Vector2(0.142f, 0.05f), new Vector2(0.12f, 0.085f), new Vector2(0.125f, 0.10f), new Vector2(0.09f, 0.14f), new Vector2(0.05f, 0.17f), new Vector2(0.025f, 0.25f), new Vector2(0f, 0.28f) }, 20), Gilt(Gold), new Vector3(0, 0.02f, 0));
                    Mk(head, Ball(0.02f, 0.026f, 0.02f), Art.Mat(Red, 0.8f, 0.9f), new Vector3(0, 0.07f, 0.14f));
                    for (int s = -1; s <= 1; s += 2) Mk(head, MeshKit.CurvedBlade(0.2f, 0.05f, s * 0.5f, 0.5f), Gilt(Gold), new Vector3(s * 0.13f, 0.05f, 0), new Vector3(0, 0, -s * 70f));
                    break;
            }
        }

        // ================================================================== UPPER (anchor: torso centre; arms get shoulder pieces)

        public static void Upper(Transform torso, Transform armL, Transform armR, int fam)
        {
            if (fam <= 1) { Attire.Upper(torso, armL, armR, fam); return; }
            if (ArmorTech.On && fam >= 2) { ArmorTech.Upper(torso, armL, armR, fam); return; }
            switch (fam)
            {
                case 0: // Kutai: bark-cloth jerkin, bead strands, red sash
                    Mk(torso, MeshKit.RoundedBox(new Vector3(0.44f, 0.42f, 0.28f), 0.08f, 4), Fabric.Mat(Fabric.Bark(Bark), Color.white), new Vector3(0, 0.03f, 0));
                    Mk(torso, MeshKit.RoundedBox(new Vector3(0.07f, 0.52f, 0.05f), 0.02f, 3), Cloth(Crimson), new Vector3(0.08f, 0.02f, 0.13f), new Vector3(0, 0, -28f));
                    for (int i = 0; i < 9; i++) { float t = i / 8f; Mk(torso, Ball(0.016f, 0.016f, 0.016f), Cloth(i % 3 == 0 ? Red : i % 3 == 1 ? Black : White), new Vector3(Mathf.Lerp(-0.12f, 0.12f, t), 0.18f - t * 0.10f - Mathf.Sin(t * Mathf.PI) * -0.03f, 0.145f)); }
                    break;
                case 1: // Tarumanagara: linen vest, indigo trim, bronze clasps
                    Mk(torso, MeshKit.RoundedBox(new Vector3(0.44f, 0.46f, 0.28f), 0.08f, 4), Fabric.Mat(Fabric.Weave(Linen, Dark(Linen, 0.85f)), Color.white), new Vector3(0, 0.02f, 0));
                    Mk(torso, MeshKit.RoundedBox(new Vector3(0.06f, 0.46f, 0.02f), 0.008f, 2), Cloth(Indigo), new Vector3(0, 0.02f, 0.142f));
                    for (int i = 0; i < 3; i++) Mk(torso, Ball(0.02f, 0.02f, 0.012f), Met(Bronze), new Vector3(0, 0.12f - i * 0.1f, 0.15f));
                    break;
                case 2: // Singasari: siping-siping, a scale jacket studded with shell discs
                    Mk(torso, MeshKit.ScaleSheet(-0.22f, 0.24f, 0.225f, 0.145f, 0.2f, 0.13f, 22, 9, 0.022f, 1.9f), Met(BrassDull), Vector3.zero);
                    Studs(torso, Cloth(Shell), 10, 0.215f, 0.2f, 0.014f, 0.62f);
                    Studs(torso, Cloth(Shell), 10, 0.22f, 0.0f, 0.014f, 0.62f);
                    for (int s = -1; s <= 1; s += 2) Mk(torso, MeshKit.RoundedBox(new Vector3(0.06f, 0.1f, 0.2f), 0.02f, 3), Cloth(Hide), new Vector3(s * 0.13f, 0.27f, 0));
                    Pauldrons(armL, armR, Hide, BrassDull, 0.085f);
                    break;
                case 3: // Sriwijaya: brass scale jerkin with gold-thread bands
                    Mk(torso, MeshKit.ScaleSheet(-0.22f, 0.24f, 0.225f, 0.145f, 0.2f, 0.13f, 24, 9, 0.02f, 1.8f), Met(Brass), Vector3.zero);
                    for (int i = 0; i < 3; i++) Mk(torso, MeshKit.Torus(0.215f - i * 0.006f, 0.008f, 28, 6), Gilt(Gold), new Vector3(0, -0.12f + i * 0.17f, 0), Vector3.zero).transform.localScale = new Vector3(1f, 1f, 0.64f);
                    Pauldrons(armL, armR, DeepBlue, Brass, 0.09f);
                    break;
                case 4: // Gowa: baju rantai hauberk with short mail sleeves and a rivet belt
                    Mk(torso, MeshKit.RoundedBox(new Vector3(0.46f, 0.54f, 0.29f), 0.085f, 4, 0.5f), Fabric.Mat(Fabric.Chain(Steel), Color.white, 0.5f, 0.75f, 1f), new Vector3(0, 0.0f, 0));
                    Mk(torso, MeshKit.Torus(0.215f, 0.012f, 28, 6), Met(Copper), new Vector3(0, -0.2f, 0)).transform.localScale = new Vector3(1f, 1f, 0.66f);
                    Mk(armL, MeshKit.TaperedCapsule(0.088f, 0.074f, 0.24f), Fabric.Mat(Fabric.Chain(Steel), Color.white, 0.5f, 0.75f), new Vector3(0, 0.0f, 0));
                    Mk(armR, MeshKit.TaperedCapsule(0.088f, 0.074f, 0.24f), Fabric.Mat(Fabric.Chain(Steel), Color.white, 0.5f, 0.75f), new Vector3(0, 0.0f, 0));
                    break;
                default: // Majapahit: golden kawaca, padaka collar and a red sash
                {
                    var tube = MeshKit.Lathe(new[] { new Vector2(0.20f, -0.24f), new Vector2(0.222f, -0.12f), new Vector2(0.225f, 0.02f), new Vector2(0.2f, 0.16f), new Vector2(0.17f, 0.25f), new Vector2(0.12f, 0.28f) }, 24);
                    Mk(torso, tube, Gilt(Gold), Vector3.zero).transform.localScale = new Vector3(1f, 1f, 0.62f);
                    Mk(torso, MeshKit.Torus(0.14f, 0.022f, 24, 8), Gilt(Gold), new Vector3(0, 0.27f, 0)).transform.localScale = new Vector3(1f, 1f, 0.8f);
                    Mk(torso, MeshKit.Lathe(new[] { new Vector2(0f, 0f), new Vector2(0.045f, 0.004f), new Vector2(0.05f, 0.012f), new Vector2(0.04f, 0.02f), new Vector2(0f, 0.025f) }, 16), Gilt(Gold), new Vector3(0, 0.12f, 0.14f), new Vector3(90, 0, 0));
                    Mk(torso, Ball(0.022f, 0.022f, 0.012f), Art.Mat(Red, 0.9f, 0.9f), new Vector3(0, 0.12f, 0.158f));
                    Mk(torso, MeshKit.RoundedBox(new Vector3(0.08f, 0.62f, 0.04f), 0.015f, 3), Cloth(Red), new Vector3(-0.07f, 0.0f, 0.1f), new Vector3(0, 0, 32f));
                    Pauldrons(armL, armR, Red, Gold, 0.1f, true);
                    break;
                }
            }
        }

        static void Pauldrons(Transform armL, Transform armR, Color under, Color metal, float r, bool wings = false)
        {
            foreach (var arm in new[] { armL, armR })
            {
                Mk(arm, MeshKit.Dome(r, r * 0.8f, 14, 6, 0.01f), Met(metal), new Vector3(0, 0.035f, 0));
                Mk(arm, MeshKit.Torus(r * 0.95f, 0.01f, 16, 6), Cloth(under), new Vector3(0, 0.03f, 0));
                if (wings) Mk(arm, MeshKit.CurvedBlade(0.16f, 0.04f, 0.4f, 0.4f), Gilt(Gold), new Vector3(0, 0.05f, 0), new Vector3(0, 0, arm.name == "ArmL" ? 75f : -75f));
            }
        }

        // ================================================================== LOWER (anchor: pelvis; legs get trousers)

        public static void Lower(Transform pelvis, Transform legL, Transform legR, int fam, Transform shinL = null, Transform shinR = null)
        {
            if (fam <= 1) { Attire.Lower(pelvis, legL, legR, shinL ?? legL.Find("Shin"), shinR ?? legR.Find("Shin"), fam); return; }
            if (ArmorTech.On && fam >= 2) { ArmorTech.Lower(pelvis, legL, legR, fam); return; }
            switch (fam)
            {
                case 0: // Kutai: bark-cloth skirt with a red band
                    MkCloth(pelvis, MeshKit.Skirt(0.2f, 0.27f, 0.36f), Fabric.Mat(Fabric.Bark(Bark), Color.white), new Vector3(0, 0.07f, 0)).transform.localScale = new Vector3(1f, 1f, 0.82f);
                    Mk(pelvis, MeshKit.Torus(0.2f, 0.018f, 24, 6), Cloth(Red), new Vector3(0, 0.06f, 0)).transform.localScale = new Vector3(1f, 1f, 0.82f);
                    break;
                case 1: // Tarumanagara: baggy lancingan trousers and a bronze belt
                    foreach (var leg in new[] { legL, legR })
                    {
                        Mk(leg, MeshKit.TaperedCapsule(0.115f, 0.1f, 0.40f), Fabric.Mat(Fabric.Weave(Indigo, Dark(Indigo, 0.75f)), Color.white), new Vector3(0, 0.01f, 0));
                        Mk(leg.Find("Shin"), MeshKit.TaperedCapsule(0.098f, 0.075f, 0.30f), Fabric.Mat(Fabric.Weave(Indigo, Dark(Indigo, 0.75f)), Color.white), new Vector3(0, 0.01f, 0));
                    }
                    Mk(pelvis, MeshKit.Torus(0.2f, 0.022f, 24, 6), Met(Bronze), new Vector3(0, 0.1f, 0)).transform.localScale = new Vector3(1f, 1f, 0.7f);
                    break;
                case 2: // Singasari: knee-length warrior kain with a checked border
                    MkCloth(pelvis, MeshKit.Skirt(0.2f, 0.25f, 0.5f), Fabric.Mat(Fabric.Check(Hide, Linen, 8), Color.white, 0.2f, 0f, 2f), new Vector3(0, 0.08f, 0)).transform.localScale = new Vector3(1f, 1f, 0.8f);
                    Mk(pelvis, MeshKit.Torus(0.2f, 0.02f, 24, 6), Cloth(Dark(Hide, 0.6f)), new Vector3(0, 0.09f, 0)).transform.localScale = new Vector3(1f, 1f, 0.8f);
                    break;
                case 3: // Sriwijaya: songket kilt with gold-thread diamonds
                    MkCloth(pelvis, MeshKit.Skirt(0.2f, 0.29f, 0.44f), Fabric.Mat(Fabric.Songket(DeepBlue, Gold), Color.white, 0.3f, 0f, 3f), new Vector3(0, 0.08f, 0)).transform.localScale = new Vector3(1f, 1f, 0.82f);
                    Mk(pelvis, MeshKit.Torus(0.2f, 0.02f, 24, 6), Gilt(Gold), new Vector3(0, 0.09f, 0)).transform.localScale = new Vector3(1f, 1f, 0.8f);
                    break;
                case 4: // Gowa: crimson silk sarong with a copper belt
                    MkCloth(pelvis, MeshKit.Skirt(0.2f, 0.25f, 0.78f, 24, 0.008f, 9), Art.Mat(Silk, 0f, 0.6f), new Vector3(0, 0.07f, 0)).transform.localScale = new Vector3(1f, 1f, 0.8f);
                    Mk(pelvis, MeshKit.Torus(0.2f, 0.024f, 24, 6), Met(Copper), new Vector3(0, 0.08f, 0)).transform.localScale = new Vector3(1f, 1f, 0.8f);
                    break;
                default: // Majapahit: gula-kelapa kilt, red over white, gold hem
                    MkCloth(pelvis, MeshKit.Skirt(0.2f, 0.3f, 0.46f), Fabric.Mat(Fabric.Check(Red, White, 16), Color.white, 0.35f, 0f, 1f), new Vector3(0, 0.08f, 0)).transform.localScale = new Vector3(1f, 1f, 0.82f);
                    Mk(pelvis, MeshKit.Torus(0.3f, 0.014f, 28, 6), Gilt(Gold), new Vector3(0, -0.37f, 0)).transform.localScale = new Vector3(1f, 1f, 0.82f);
                    Mk(pelvis, MeshKit.Torus(0.2f, 0.024f, 24, 6), Gilt(Gold), new Vector3(0, 0.09f, 0)).transform.localScale = new Vector3(1f, 1f, 0.8f);
                    break;
            }
        }

        // ================================================================== GLOVES (anchor: forearm)

        public static void Gloves(Transform forearm, int fam)
        {
            if (fam <= 1) { Attire.Gloves(forearm, fam); return; }
            if (ArmorTech.On && fam >= 2) { ArmorTech.Gloves(forearm, fam); return; }
            Material m; float r = 0.062f; float len = 0.2f;
            switch (fam)
            {
                case 0: m = Fabric.Mat(Fabric.Rattan(Rattan, Bark), Color.white); break;
                case 1: m = Fabric.Mat(Fabric.Weave(Linen, Dark(Linen, 0.8f)), Color.white); break;
                case 2: m = Cloth(Hide); break;
                case 3: m = Met(Brass); break;
                case 4: m = Fabric.Mat(Fabric.Chain(Steel), Color.white, 0.5f, 0.75f); break;
                default: m = Gilt(Gold); r = 0.068f; break;
            }
            Mk(forearm, MeshKit.TaperedCapsule(r, r * 0.82f, len), m, new Vector3(0, -0.01f, 0));
            Mk(forearm, MeshKit.Torus(r * 0.95f, 0.012f, 16, 6), fam == 0 ? Cloth(Crimson) : Met(fam >= 3 ? Gold : Bronze), new Vector3(0, 0.0f, 0));
            if (fam == 2) Studs(forearm, Cloth(Shell), 8, r * 1.02f, -0.08f, 0.011f);
            if (fam == 5) Mk(forearm, MeshKit.Lathe(new[] { new Vector2(0.06f, 0f), new Vector2(0.105f, -0.02f), new Vector2(0.085f, -0.08f) }, 14), Gilt(Gold), new Vector3(0, -0.07f, 0));
        }

        // ================================================================== BOOTS (anchor: shin; foot attached to the shin end)

        public static void Boots(Transform shin, int fam)
        {
            if (fam <= 1) { Attire.Boots(shin, fam); return; }
            if (ArmorTech.On && fam >= 2) { ArmorTech.Boots(shin, fam); return; }
            Material m; Color strap = Bronze;
            switch (fam)
            {
                case 0: m = Fabric.Mat(Fabric.Bark(Bark), Color.white); strap = Crimson; break;
                case 1: m = Fabric.Mat(Fabric.Weave(Linen, Dark(Linen, 0.85f)), Color.white); break;
                case 2: m = Cloth(Hide); strap = Shell; break;
                case 3: m = Cloth(DeepBlue); strap = Brass; break;
                case 4: m = Met(Steel); strap = Copper; break;
                default: m = Gilt(Gold); strap = Red; break;
            }
            bool sandal = fam <= 1;
            if (!sandal) Mk(shin, MeshKit.TaperedCapsule(0.072f, 0.058f, 0.3f), m, new Vector3(0, -0.02f, 0));
            else for (int i = 0; i < 3; i++) Mk(shin, MeshKit.Torus(0.052f, 0.008f, 12, 5), Cloth(strap), new Vector3(0, -0.12f - i * 0.07f, 0));
            Mk(shin, MeshKit.RoundedBox(new Vector3(0.115f, sandal ? 0.03f : 0.085f, 0.27f), 0.012f, 3), m, new Vector3(0, -0.40f, 0.055f));
            if (!sandal) Mk(shin, MeshKit.Torus(0.068f, 0.012f, 14, 6), fam >= 3 ? Met(Gold) : Met(strap), new Vector3(0, -0.08f, 0));
            if (fam == 5) Mk(shin, MeshKit.CurvedBlade(0.14f, 0.04f, 0.3f, 0.4f), Gilt(Gold), new Vector3(0, -0.02f, 0.07f), new Vector3(0, 0, 180f));
        }

        // ================================================================== SHIELD (anchor: left forearm)

        public static void Shield(Transform forearm, int fam)
        {
            var root = new GameObject("Shield").transform;
            root.SetParent(forearm, false);
            root.gameObject.AddComponent<StanceItem>();
            root.localPosition = new Vector3(-0.08f, -0.2f, 0.06f);
            if (fam == 0)
            {
                // Talawang: long, slightly curved board from head to knee, hornbill stripes in red, black and white.
                Mk(root, MeshKit.RoundedBox(new Vector3(0.32f, 1.0f, 0.045f), 0.02f, 4), Cloth(Bark), new Vector3(-0.04f, 0.1f, 0.0f), new Vector3(0, 90f, 0));
                for (int i = 0; i < 5; i++) Mk(root, MeshKit.RoundedBox(new Vector3(0.28f, 0.07f, 0.012f), 0.004f, 2), Cloth(i % 3 == 0 ? Red : i % 3 == 1 ? Black : White), new Vector3(-0.065f, 0.4f - i * 0.17f, 0), new Vector3(0, 90f, 0));
                Mk(root, Ball(0.045f, 0.06f, 0.02f), Cloth(Black), new Vector3(-0.07f, 0.1f, 0));
                return;
            }
            float r = fam == 5 ? 0.3f : fam == 4 ? 0.27f : 0.25f;
            Color face = fam == 1 ? Hide : fam == 2 ? Hide : fam == 3 ? Brass : fam == 4 ? Steel : Red;
            var disc = MeshKit.Lathe(new[] { new Vector2(0f, -0.01f), new Vector2(r * 0.55f, 0f), new Vector2(r * 0.97f, 0.01f), new Vector2(r, 0.03f), new Vector2(r * 0.98f, 0.05f), new Vector2(r * 0.3f, 0.05f), new Vector2(0f, 0.065f) }, 28);
            Mk(root, disc, fam >= 3 ? Met(face) : Cloth(face), new Vector3(-0.06f, 0.05f, 0), new Vector3(0, 0, 90f));
            Mk(root, MeshKit.Torus(r, 0.016f, 28, 7), Met(fam == 2 ? Bronze : fam == 3 ? Gold : fam == 4 ? Copper : Gold), new Vector3(-0.06f, 0.05f, 0), new Vector3(0, 0, 90f));
            Mk(root, Ball(0.07f, 0.04f, 0.07f), Gilt(Gold), new Vector3(-0.115f, 0.05f, 0), new Vector3(0, 0, 90f));
            if (fam == 5) // Surya Majapahit: the eight-rayed sun
                for (int k = 0; k < 8; k++) Mk(root, MeshKit.CurvedBlade(0.2f, 0.035f, 0f, 0.3f), Gilt(Gold), new Vector3(-0.085f, 0.05f + Mathf.Cos(k * 45f * Mathf.Deg2Rad) * 0.0f, 0), new Vector3(0, 0, 90f) + new Vector3(k * 45f, 0, 0));
            if (fam == 2 || fam == 4) Studs(root, Met(Copper), 10, r * 0.78f, 0.06f, 0.013f);
        }

        static Color Dark(Color c, float k) { return new Color(c.r * k, c.g * k, c.b * k, 1f); }
    }
}
