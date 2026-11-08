using UnityEngine;

namespace Lemurian
{
    /// Advanced armor for both peoples (lore: Atlanteans run on Vein crystal tech, Garudhar forge with geothermal "living" metal).
    /// Nusantara forms survive (kawaca breastplate, siping-siping plates, hornbill casque, Surya Majapahit rays) but are built as sleek
    /// alloy plates with glowing conduits instead of cloth, rattan and bare scales.
    /// family -> people/tier: even Garudhar, odd Atlantean; tier = family / 2 (0 Kutai, 1 Tarumanagara, 2 Singasari, ... 18 Auric Ember, 19 Auric Tide)
    /// Every piece is a child of exactly one body part, so nothing crosses a joint.
    public static class ArmorTech
    {
        /// True while a skinned (VRM) body is dressed: the body regions are cut from the body mesh as shells (Attire.Shells), so only the decorations are built here.
        public static bool Skinned;
        public static readonly bool On = System.Environment.GetEnvironmentVariable("LEMURIAN_OLDARMOR") == null;

        static bool Atl(int fam) { return (fam & 1) == 1; } // even Garudhar, odd Atlantean across all ten sets
        static int Tier(int fam) { return fam / 2; }

        public sealed class Pal { public Material Base, Trim, Under, Glow, Accent; public Color GlowCol; }

        /// One base colour per set tier (0..9), so the ladder reads at a glance: pale levy kit, gold high empire,
        /// then sea-steel that darkens toward the carbon-and-crystal cap.
        static readonly Color[] AtlBase =
        {
            new Color(0.80f, 0.84f, 0.88f), new Color(0.70f, 0.78f, 0.88f), new Color(0.95f, 0.80f, 0.34f),
            new Color(0.56f, 0.78f, 0.84f), new Color(0.36f, 0.66f, 0.80f), new Color(0.62f, 0.74f, 0.86f),
            new Color(0.30f, 0.56f, 0.75f), new Color(0.22f, 0.60f, 0.70f), new Color(0.16f, 0.40f, 0.60f),
            new Color(0.10f, 0.14f, 0.18f),
        };
        static readonly Color[] AtlTrim =
        {
            new Color(0.90f, 0.72f, 0.28f), new Color(0.88f, 0.72f, 0.30f), new Color(0.98f, 0.86f, 0.45f),
            new Color(0.70f, 0.90f, 0.92f), new Color(0.55f, 0.85f, 0.90f), new Color(0.80f, 0.88f, 0.95f),
            new Color(0.45f, 0.80f, 0.92f), new Color(0.30f, 0.90f, 0.95f), new Color(0.22f, 0.80f, 0.88f),
            new Color(0.20f, 0.95f, 1.00f),
        };
        static readonly Color[] GarBase =
        {
            new Color(0.20f, 0.17f, 0.16f), new Color(0.17f, 0.15f, 0.15f), new Color(0.48f, 0.32f, 0.20f),
            new Color(0.62f, 0.40f, 0.22f), new Color(0.45f, 0.24f, 0.16f), new Color(0.30f, 0.26f, 0.26f),
            new Color(0.40f, 0.18f, 0.14f), new Color(0.30f, 0.12f, 0.10f), new Color(0.18f, 0.10f, 0.10f),
            new Color(0.10f, 0.11f, 0.12f),
        };
        static readonly Color[] GarTrim =
        {
            new Color(0.72f, 0.36f, 0.20f), new Color(0.72f, 0.36f, 0.20f), new Color(0.70f, 0.40f, 0.22f),
            new Color(0.85f, 0.55f, 0.25f), new Color(1.00f, 0.55f, 0.25f), new Color(0.55f, 0.50f, 0.48f),
            new Color(0.95f, 0.40f, 0.18f), new Color(1.00f, 0.42f, 0.15f), new Color(1.00f, 0.46f, 0.12f),
            new Color(1.00f, 0.50f, 0.12f),
        };

        static int Ti(int fam) { return Mathf.Clamp(Tier(fam), 0, 9); }
        public static Color BaseColor(int fam) { return Atl(fam) ? AtlBase[Ti(fam)] : GarBase[Ti(fam)]; }
        public static Color TrimColor(int fam) { return Atl(fam) ? AtlTrim[Ti(fam)] : GarTrim[Ti(fam)]; }
        /// Seam and aura colour. Each people keeps its light (sea-cyan, forge-orange) but it burns whiter toward the carbon cap.
        public static Color GlowColor(int fam) { return Color.Lerp(Atl(fam) ? new Color(0.15f, 0.95f, 1f) : new Color(1f, 0.46f, 0.12f), Color.white, Ti(fam) / 9f * 0.3f); }
        /// Geometry grows with the set only while it stays readable: past tier 3 the plate gets richer, not bigger.
        static int G(int t) { return Mathf.Min(t, 3); }

        public static Pal P(int fam)
        {
            int t = Ti(fam);
            bool carbon = t >= 9;
            var p = new Pal();
            Color b = BaseColor(fam), trim = TrimColor(fam);
            if (Atl(fam))
            {
                p.GlowCol = GlowColor(fam);
                p.Base = Art.Metal(b, carbon ? 0.45f : 0.78f, carbon ? 0.6f : 0.85f);
                p.Trim = Art.Metal(trim, carbon ? 0.6f : 0.85f, 0.95f);
                p.Under = Art.Metal(new Color(b.r * 0.25f, b.g * 0.35f, b.b * 0.5f), 0.5f, 0.6f);
                p.Accent = Art.Mat(t == 2 ? new Color(0.82f, 0.10f, 0.12f) : new Color(0.08f, 0.30f, 0.45f), 0f, 0.4f);
            }
            else
            {
                p.GlowCol = GlowColor(fam);
                p.Base = Art.Metal(b, carbon ? 0.45f : 0.65f, carbon ? 0.65f : 0.9f);
                p.Trim = Art.Metal(trim, 0.7f, 0.9f);
                p.Under = Art.Metal(new Color(b.r * 0.4f, b.g * 0.4f, b.b * 0.4f), 0.4f, 0.8f);
                p.Accent = Art.Mat(new Color(0.78f, 0.08f, 0.08f), 0f, 0.4f);
            }
            p.Glow = Art.Mat(p.GlowCol, 2.0f + t * 0.2f, 0.6f);
            return p;
        }

        static GameObject Mk(Transform p, Mesh m, Material mat, Vector3 pos, Vector3 euler = default, float s = 1f) { return Armor.Mk(p, m, mat, pos, euler, s); }
        static Mesh Box(float x, float y, float z, float r = 0.02f) { return MeshKit.RoundedBox(new Vector3(x, y, z), r, 3, 0.5f); }
        static Mesh Ball(float rx, float ry, float rz)
        {
            var pr = new Vector2[9];
            for (int i = 0; i < 9; i++) { float a = -Mathf.PI * 0.5f + i / 8f * Mathf.PI; pr[i] = new Vector2(Mathf.Cos(a) * (rx + rz) * 0.5f, Mathf.Sin(a) * ry); }
            return MeshKit.Lathe(pr, 14, 1f, "Ball");
        }
        static Mesh Gem(float r, float h)   // double pyramid crystal
        {
            return MeshKit.Lathe(new[] { new Vector2(0.001f, -h), new Vector2(r, -h * 0.25f), new Vector2(r * 0.9f, h * 0.25f), new Vector2(0.001f, h) }, 6, 1f, "Gem");
        }

        // ================================================================== HEAD

        public static void Head(Transform head, int fam)
        {
            var p = P(fam); int t = Tier(fam); bool a = Atl(fam);
            if (a)
            {
                // Sleek cranial shell, gold circlet, forehead Vein crystal, swept fins; Majapahit adds a fan of sun rays.
                Mk(head, MeshKit.Dome(0.135f, 0.12f, 20, 8), p.Base, new Vector3(0, 0.02f, -0.004f));
                Mk(head, MeshKit.Torus(0.133f, 0.012f, 24, 6), p.Trim, new Vector3(0, 0.032f, 0));
                Mk(head, Gem(0.022f, 0.045f), p.Glow, new Vector3(0, 0.07f, 0.125f));
                foreach (int s in new[] { -1, 1 })
                {
                    Mk(head, Box(0.026f, 0.11f, 0.12f, 0.012f), p.Base, new Vector3(s * 0.128f, -0.02f, 0.0f));                       // cheek plate
                    Mk(head, Box(0.006f, 0.08f, 0.01f, 0.003f), p.Glow, new Vector3(s * 0.143f, -0.02f, 0.045f));
                    Mk(head, MeshKit.CurvedBlade(0.26f + G(t) * 0.03f, 0.05f, 0.25f, 0.45f), p.Trim, new Vector3(s * 0.11f, 0.06f, -0.06f), new Vector3(-72f, 0, s * 24f));   // swept wing fins
                }
                if (t == 2)
                    for (int k = -2; k <= 2; k++) Mk(head, MeshKit.CurvedBlade(0.17f - Mathf.Abs(k) * 0.02f, 0.03f, 0f, 0.3f), p.Trim, new Vector3(k * 0.035f, 0.115f, 0.01f), new Vector3(-8f, 0, -k * 20f));
                if (t >= 1) Mk(head, MeshKit.Torus(0.1f, 0.01f, 20, 6), p.Glow, new Vector3(0, 0.1f, 0), new Vector3(-12f, 0, 0));
            }
            else
            {
                // Hornbill casque cast in volcanic alloy: forward crest, ember brow-slit, red/white/black heat fins at the back.
                Mk(head, MeshKit.Dome(0.138f, 0.115f, 20, 8), p.Base, new Vector3(0, 0.025f, 0));
                Mk(head, MeshKit.Torus(0.134f, 0.014f, 24, 6), p.Trim, new Vector3(0, 0.035f, 0));
                Mk(head, Box(0.17f, 0.012f, 0.012f, 0.004f), p.Glow, new Vector3(0, 0.045f, 0.128f));
                Mk(head, MeshKit.CurvedBlade(0.2f + G(t) * 0.03f, 0.07f, 0.55f, 0.5f), p.Trim, new Vector3(0, 0.1f, 0.06f), new Vector3(38f, 0, 0), 1f).transform.localScale = new Vector3(0.5f, 1f, 1f);
                foreach (int s in new[] { -1, 1 }) Mk(head, Box(0.026f, 0.1f, 0.1f, 0.012f), p.Base, new Vector3(s * 0.13f, -0.025f, 0f));
                for (int k = -2 - G(t); k <= 2 + G(t); k++)
                    Mk(head, MeshKit.CurvedBlade(0.34f - Mathf.Abs(k) * 0.02f, 0.045f, 0.35f, 0.4f), Art.Mat(Mathf.Abs(k) % 3 == 0 ? new Color(0.78f, 0.08f, 0.08f) : Mathf.Abs(k) % 3 == 1 ? new Color(0.94f, 0.93f, 0.9f) : new Color(0.07f, 0.07f, 0.08f), 0f, 0.4f),
                        new Vector3(k * 0.034f, 0.09f, -0.1f), new Vector3(-62f, 0, k * 14f));
            }
        }

        // ================================================================== UPPER (anchor: torso centre; shoulders on the arm pivots)

        public static void Upper(Transform torso, Transform armL, Transform armR, int fam)
        {
            var p = P(fam); int t = Tier(fam); bool a = Atl(fam);
            // Kawaca/siping-siping breastplate: two pectoral plates over segmented abdomen bands.
            if (!Skinned)
            {
                foreach (int s in new[] { -1, 1 })
                {
                    Mk(torso, Box(0.205f, 0.23f, 0.15f, 0.045f), p.Base, new Vector3(s * 0.105f, 0.14f, 0.02f), new Vector3(8f, 0, s * -4f));
                    Mk(torso, Box(0.012f, 0.2f, 0.01f, 0.004f), p.Glow, new Vector3(s * 0.045f, 0.14f, 0.1f), new Vector3(8f, 0, s * 8f));
                }
                for (int i = 0; i < 4; i++) Mk(torso, Box(0.3f - i * 0.012f, 0.058f, 0.2f, 0.022f), i % 2 == 0 ? p.Base : p.Under, new Vector3(0, 0.01f - i * 0.058f, 0.0f));
            }
            Mk(torso, MeshKit.Torus(0.1f, 0.018f, 20, 6), p.Trim, new Vector3(0, 0.28f, 0)).transform.localScale = new Vector3(1.15f, 1f, 0.9f);   // collar
            Mk(torso, Box(0.34f, 0.03f, 0.2f, 0.012f), p.Trim, new Vector3(0, -0.215f, 0));                                                       // belt line
            if (a)
            {
                Mk(torso, Gem(0.05f, 0.11f), p.Glow, new Vector3(0, 0.14f, 0.115f));                                                            // Vein core
                Mk(torso, Box(0.04f, 0.03f, 0.02f, 0.008f), p.Trim, new Vector3(0, -0.215f, 0.105f));
                // back reactor: a ring of light on the spine
                Mk(torso, MeshKit.Torus(0.06f, 0.012f, 20, 6), p.Glow, new Vector3(0, 0.12f, -0.115f), new Vector3(90f, 0, 0));
                Mk(torso, Box(0.14f, 0.2f, 0.06f, 0.03f), p.Base, new Vector3(0, 0.1f, -0.13f));
                if (t >= 1) Mk(torso, MeshKit.Torus(0.12f, 0.01f, 24, 6), p.Glow, new Vector3(0, -0.03f, 0), new Vector3(0, 0, 0)).transform.localScale = new Vector3(1.4f, 1f, 0.95f);
                if (t == 2) // gula kelapa sash in energy cloth, red over white
                {
                    Mk(torso, Box(0.07f, 0.55f, 0.012f, 0.004f), Art.Mat(new Color(0.85f, 0.10f, 0.12f), 0.4f, 0.4f), new Vector3(0.07f, 0.04f, 0.155f), new Vector3(0, 0, -32f));
                    Mk(torso, Box(0.035f, 0.55f, 0.012f, 0.004f), Art.Mat(Color.white, 0.3f, 0.4f), new Vector3(0.12f, 0.04f, 0.158f), new Vector3(0, 0, -32f));
                }
            }
            else
            {
                Mk(torso, MeshKit.Lathe(new[] { new Vector2(0.001f, 0f), new Vector2(0.05f, 0.005f), new Vector2(0.055f, 0.02f), new Vector2(0.001f, 0.03f) }, 18, 1f, "Core"), p.Glow, new Vector3(0, 0.14f, 0.118f), new Vector3(90f, 0, 0));
                for (int i = 0; i < 3; i++) Mk(torso, Box(0.2f - i * 0.03f, 0.012f, 0.012f, 0.004f), p.Glow, new Vector3(0, -0.02f - i * 0.045f, 0.1f));
                // heat fins on the back: forged feathers
                for (int k = -1; k <= 1; k++) Mk(torso, MeshKit.CurvedBlade(0.26f + G(t) * 0.03f, 0.05f, 0.2f, 0.4f), p.Trim, new Vector3(k * 0.08f, 0.2f, -0.12f), new Vector3(-28f, 0, k * 22f));
                if (t >= 1) foreach (int s in new[] { -1, 1 }) Mk(torso, Box(0.02f, 0.18f, 0.18f, 0.008f), p.Glow, new Vector3(s * 0.172f, 0.0f, 0f));
            }
            // pauldrons: layered shells (each on its own shoulder pivot)
            foreach (var arm in new[] { armL, armR })
            {
                float s = arm == armL ? -1f : 1f;
                Mk(arm, MeshKit.Dome(0.1f + G(t) * 0.012f, 0.075f, 16, 6), p.Base, new Vector3(s * 0.04f, 0.035f, 0f), new Vector3(0, 0, s * 20f));
                Mk(arm, MeshKit.Torus(0.1f + G(t) * 0.012f, 0.012f, 20, 6), p.Trim, new Vector3(s * 0.04f, 0.035f, 0f), new Vector3(0, 0, s * 20f));
                Mk(arm, Box(0.1f, 0.05f, 0.11f, 0.02f), p.Base, new Vector3(s * 0.052f, -0.02f, 0f), new Vector3(0, 0, s * 25f));
                if (a) Mk(arm, Gem(0.014f, 0.03f), p.Glow, new Vector3(s * 0.085f, 0.04f, 0f));
                else for (int k = 0; k < 2 + G(t); k++) Mk(arm, MeshKit.CurvedBlade(0.1f + G(t) * 0.03f, 0.025f, 0f, 0.3f), p.Trim, new Vector3(s * 0.08f, 0.06f, (k - 0.5f * (1 + G(t))) * 0.045f), new Vector3(0, 0, -s * 62f));
                // upper-arm guard
                Mk(arm, MeshKit.TaperedCapsule(0.062f, 0.055f, 0.17f, 12, 2), p.Base, new Vector3(0, -0.07f, 0)).transform.localScale = new Vector3(1.12f, 1f, 1.12f);
                Mk(arm, MeshKit.Torus(0.063f, 0.01f, 16, 5), p.Glow, new Vector3(0, -0.13f, 0));
            }
        }

        // ================================================================== LOWER (belt on the pelvis; one thigh plate per leg so nothing clips when walking)

        public static void Lower(Transform pelvis, Transform legL, Transform legR, int fam)
        {
            var p = P(fam); int t = Tier(fam); bool a = Atl(fam);
            Mk(pelvis, MeshKit.Torus(0.185f, 0.022f, 24, 6), p.Trim, new Vector3(0, 0.08f, 0)).transform.localScale = new Vector3(1f, 1f, 0.72f);
            Mk(pelvis, Box(0.11f, 0.08f, 0.04f, 0.015f), p.Trim, new Vector3(0, 0.055f, 0.135f));
            Mk(pelvis, a ? Gem(0.018f, 0.04f) : Ball(0.022f, 0.022f, 0.01f), p.Glow, new Vector3(0, 0.055f, 0.16f));
            if (!Skinned) Mk(pelvis, Box(0.26f, 0.1f, 0.18f, 0.04f), p.Under, new Vector3(0, -0.02f, 0));
            // short front/back tassets, hung from the belt
            Mk(pelvis, Box(0.14f, 0.15f + G(t) * 0.03f, 0.02f, 0.01f), p.Base, new Vector3(0, -0.07f, 0.13f), new Vector3(-6f, 0, 0));
            Mk(pelvis, Box(0.2f, 0.12f, 0.02f, 0.01f), p.Base, new Vector3(0, -0.06f, -0.13f), new Vector3(6f, 0, 0));
            if (t == 2 && a) Mk(pelvis, Box(0.06f, 0.4f, 0.012f, 0.004f), Art.Mat(new Color(0.85f, 0.10f, 0.12f), 0.3f, 0.4f), new Vector3(0.05f, -0.2f, 0.14f));
            foreach (var leg in new[] { legL, legR })
            {
                float s = leg == legL ? -1f : 1f;
                if (!Skinned) Mk(leg, MeshKit.TaperedCapsule(0.105f, 0.082f, 0.4f, 14, 3), p.Under, new Vector3(0, 0.01f, 0));                    // thigh sleeve
                if (!Skinned) Mk(leg, Box(0.12f, 0.24f, 0.15f, 0.04f), p.Base, new Vector3(s * 0.01f, -0.14f, 0.012f));                           // thigh plate
                if (!Skinned) Mk(leg, Box(0.008f, 0.2f, 0.008f, 0.003f), p.Glow, new Vector3(s * 0.062f, -0.14f, 0.07f));
                if (!Skinned) Mk(leg, Box(0.13f, 0.07f, 0.12f, 0.03f), p.Trim, new Vector3(s * 0.01f, 0.01f, 0.0f));                              // hip cap
                var shinT = leg.Find("Shin"); if (shinT != null && !Skinned) Mk(shinT, Ball(0.075f, 0.065f, 0.07f), p.Trim, new Vector3(0, 0.02f, 0.03f));  // knee cap
            }
        }

        // ================================================================== GLOVES

        public static void Gloves(Transform fore, int fam)
        {
            var p = P(fam); bool a = Atl(fam); int t = Tier(fam);
            if (!Skinned) Mk(fore, MeshKit.TaperedCapsule(0.058f, 0.046f, 0.2f, 12, 2), p.Base, new Vector3(0, -0.01f, 0)).transform.localScale = new Vector3(1.1f, 1f, 1.1f);
            if (!Skinned) Mk(fore, MeshKit.Torus(0.058f, 0.01f, 16, 5), p.Trim, new Vector3(0, -0.2f, 0));
            if (!Skinned) Mk(fore, MeshKit.Torus(0.06f, 0.008f, 16, 5), p.Glow, new Vector3(0, -0.06f, 0));
            if (!Skinned) Mk(fore, Box(0.08f, 0.06f, 0.035f, 0.014f), p.Trim, new Vector3(0, -0.325f, -0.02f));   // back-of-hand plate
            if (!a) for (int k = 0; k < 3; k++) Mk(fore, MeshKit.CurvedBlade(0.05f + G(t) * 0.015f, 0.014f, 0f, 0.3f), p.Trim, new Vector3(-0.025f + k * 0.025f, -0.35f, -0.03f), new Vector3(150f, 0, 0));
            else Mk(fore, Gem(0.012f, 0.025f), p.Glow, new Vector3(0, -0.325f, -0.045f));
        }

        // ================================================================== BOOTS (anchor: shin)

        public static void Boots(Transform shin, int fam)
        {
            var p = P(fam); bool a = Atl(fam); int t = Tier(fam);
            if (!Skinned)
            {
                Mk(shin, MeshKit.TaperedCapsule(0.07f, 0.052f, 0.34f, 12, 2), p.Base, new Vector3(0, 0.0f, 0));                   // greave
                Mk(shin, Box(0.07f, 0.26f, 0.04f, 0.018f), p.Trim, new Vector3(0, -0.15f, 0.06f));
                Mk(shin, Box(0.008f, 0.22f, 0.008f, 0.003f), p.Glow, new Vector3(0, -0.15f, 0.083f));
                Mk(shin, MeshKit.Torus(0.056f, 0.012f, 16, 5), p.Trim, new Vector3(0, -0.34f, 0));                                // ankle cuff
                // sleek boot: low heel, arched instep, up-turned toe cap
                Mk(shin, Box(0.088f, 0.05f, 0.17f, 0.022f), p.Under, new Vector3(0, -0.385f, 0.03f));
                Mk(shin, Box(0.085f, 0.045f, 0.12f, 0.022f), p.Base, new Vector3(0, -0.385f, 0.115f), new Vector3(-10f, 0, 0));
                Mk(shin, Box(0.09f, 0.02f, 0.2f, 0.01f), p.Trim, new Vector3(0, -0.412f, 0.055f));                                // sole
                Mk(shin, Box(0.07f, 0.01f, 0.05f, 0.004f), p.Glow, new Vector3(0, -0.36f, 0.16f));
            }
            if (!a && t >= 1) Mk(shin, MeshKit.CurvedBlade(0.1f, 0.03f, 0.3f, 0.4f), p.Trim, new Vector3(0, -0.26f, -0.05f), new Vector3(-150f, 0, 0));
        }

        // ================================================================== SHIELD extra (glow rim, called after the classic shield is built)

        public static void ShieldGlow(Transform root, int fam, float r)
        {
            var p = P(fam);
            Mk(root, MeshKit.Torus(r * 0.82f, 0.012f, 28, 6), p.Glow, new Vector3(-0.075f, 0.05f, 0), new Vector3(0, 0, 90f));
        }
    }
}
