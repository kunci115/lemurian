using UnityEngine;

namespace Lemurian
{
    /// Non-humanoid enemies built from MeshKit meshes: smooth shells, tapered limbs, carved faces, glowing seams.
    public static class Creatures
    {
        static Material Rock(Color tint) { return Art.Textured("gray_rocks", new Color(Mathf.Min(1f, tint.r * 2f), Mathf.Min(1f, tint.g * 2f), Mathf.Min(1f, tint.b * 2f)), 0.15f); }
        static Material Gravel(Color tint) { return Art.Textured("gray_rocks", tint, 0.1f); }
        static Material Crystal(Color c, float e = 0.9f) { return Art.Mat(c, e, 0.9f); }
        static Material Glow(Color c, float e = 2.0f) { return Art.Mat(c, e, 0.9f); }
        static Material Skin(Color c) { return Art.Mat(c, 0f, 0.35f); }

        static Transform Pivot(Transform parent, string name, Vector3 pos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            return t;
        }

        static GameObject Mk(Transform p, Mesh m, Material mat, Vector3 pos, Vector3 euler, Vector3 scale)
        {
            var g = Armor.Mk(p, m, mat, pos, euler, 1f);
            g.transform.localScale = scale;
            return g;
        }

        static Mesh Ell(float rx, float ry, float rz) { return MeshKit.Lathe(Prof(rx, ry, rz), 18, 1f, "Ellipsoid"); }

        static Vector2[] Prof(float rx, float ry, float rz)
        {
            var p = new Vector2[11];
            float r = (rx + rz) * 0.5f;
            for (int i = 0; i < 11; i++) { float a = -Mathf.PI * 0.5f + i / 10f * Mathf.PI; p[i] = new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * ry); }
            return p;
        }

        static Mesh Cone(float r, float h, int seg = 10) { return MeshKit.Lathe(new[] { new Vector2(r, 0f), new Vector2(r * 0.55f, h * 0.45f), new Vector2(0.0005f, h) }, seg, 1f, "Cone"); }

        /// A soft light that marks the stronger outpost variants.
        static void Glow(Transform vis, Color c)
        {
            Art.PointLight(vis, new Vector3(0, 1.1f, 0), c, 5f, 0.8f);
        }

        public static GameObject TryBuild(ushort kind)
        {
            var root = new GameObject("Mob" + kind);
            var vis = Pivot(root.transform, "Visual", Vector3.zero);
            var a = root.AddComponent<ActorAnim>();
            a.Visual = vis;
            bool ok = true;
            switch (kind)
            {
                case 1: Crab(vis, a); break;
                case 2: Hare(vis, a); break;
                case 3: Arca(vis, a); break;
                case 4: Kunang(vis, a); break;
                case 5: Todak(vis, a); break;
                case 9: Strider(vis, a); break;
                case 10: Imp(vis, a); break;
                case 11: Boar(vis, a); break;
                case 14: Colossus(vis, a); break;
                // Outpost monsters (levels 10-20) reuse the shapes of the hub monsters at another size, with a glow in their people's colour.
                case 15: Crab(vis, a); vis.localScale = Vector3.one * 1.55f; Glow(vis, new Color(0.3f, 0.9f, 1f)); break;
                case 16: Kunang(vis, a); vis.localScale = Vector3.one * 2.0f; Glow(vis, new Color(0.6f, 0.5f, 1f)); break;
                case 17: Arca(vis, a); vis.localScale = Vector3.one * 1.7f; Glow(vis, new Color(0.3f, 0.9f, 1f)); break;
                case 18: Strider(vis, a); vis.localScale = Vector3.one * 1.25f; Glow(vis, new Color(1f, 0.55f, 0.15f)); break;
                case 19: Boar(vis, a); vis.localScale = Vector3.one * 0.85f; Glow(vis, new Color(1f, 0.45f, 0.1f)); break;
                case 20: Colossus(vis, a); vis.localScale = Vector3.one * 0.8f; Glow(vis, new Color(1f, 0.5f, 0.12f)); break;
                default: ok = false; break;
            }
            if (!ok) { Object.Destroy(root); return null; }
            return root;
        }

        // ---------------------------------------------------------------- Crystal Yuyu

        static void Crab(Transform v, ActorAnim a)
        {
            var shell = Crystal(new Color(0.28f, 0.78f, 0.74f), 0.55f);
            var dark = Crystal(new Color(0.10f, 0.40f, 0.42f), 0.25f);
            Mk(v, Ell(0.5f, 0.24f, 0.4f), shell, new Vector3(0, 0.36f, 0), Vector3.zero, Vector3.one);
            Mk(v, Ell(0.46f, 0.12f, 0.36f), dark, new Vector3(0, 0.22f, 0), Vector3.zero, Vector3.one);
            for (int i = 0; i < 5; i++) // crystal dust grown into spikes along the back
            {
                float x = (i - 2) * 0.13f;
                Mk(v, Cone(0.05f, 0.2f + (2 - Mathf.Abs(i - 2)) * 0.07f), Crystal(new Color(0.6f, 1f, 0.95f), 1.3f), new Vector3(x, 0.54f, -0.05f), new Vector3(-12f, 0, x * 30f), Vector3.one);
            }
            for (int s = -1; s <= 1; s += 2)
            {
                // eye stalks
                Mk(v, MeshKit.TaperedCapsule(0.018f, 0.014f, 0.13f), shell, new Vector3(s * 0.12f, 0.66f, 0.3f), new Vector3(-20f, 0, 0), Vector3.one);
                Mk(v, Ell(0.034f, 0.034f, 0.034f), Glow(Color.white, 0.8f), new Vector3(s * 0.12f, 0.69f, 0.33f), Vector3.zero, Vector3.one);
                // claws: an arm pivot, a forearm and two pincers
                var arm = Pivot(v, s < 0 ? "ArmL" : "ArmR", new Vector3(s * 0.46f, 0.38f, 0.18f));
                Mk(arm, MeshKit.TaperedCapsule(0.06f, 0.05f, 0.24f), shell, new Vector3(s * 0.04f, 0, 0), new Vector3(0, 0, s * 38f), Vector3.one);
                Mk(arm, MeshKit.CurvedBlade(0.26f, 0.07f, 0.35f * -s, 0.8f), Crystal(new Color(0.95f, 0.55f, 0.38f), 0.35f), new Vector3(s * 0.14f, -0.12f, 0.1f), new Vector3(-80f, 0, s * -15f), Vector3.one);
                Mk(arm, MeshKit.CurvedBlade(0.22f, 0.055f, 0.3f * s, 0.7f), Crystal(new Color(0.95f, 0.55f, 0.38f), 0.35f), new Vector3(s * 0.14f, -0.12f, 0.1f), new Vector3(-80f, 0, s * 20f), Vector3.one);
                if (s < 0) a.ArmL = arm; else a.ArmR = arm;
                // six legs
                for (int l = 0; l < 3; l++)
                    Mk(v, MeshKit.TaperedCapsule(0.035f, 0.02f, 0.28f), dark, new Vector3(s * 0.42f, 0.3f, -0.16f + l * 0.16f), new Vector3(l * 6f - 6f, 0, s * 62f), Vector3.one);
            }
            a.SwingDeg = 10f;
        }

        // ---------------------------------------------------------------- Cinder Hare

        static void Hare(Transform v, ActorAnim a)
        {
            var fur = Skin(new Color(0.34f, 0.29f, 0.28f));
            var ember = Glow(new Color(1f, 0.5f, 0.15f), 1.6f);
            Mk(v, Ell(0.26f, 0.24f, 0.4f), fur, new Vector3(0, 0.38f, -0.05f), new Vector3(0, 0, 0), Vector3.one);
            Mk(v, Ell(0.17f, 0.17f, 0.2f), fur, new Vector3(0, 0.55f, 0.32f), Vector3.zero, Vector3.one);
            Mk(v, Ell(0.1f, 0.09f, 0.09f), Skin(new Color(0.22f, 0.18f, 0.18f)), new Vector3(0, 0.5f, 0.5f), Vector3.zero, Vector3.one);
            for (int s = -1; s <= 1; s += 2)
            {
                Mk(v, MeshKit.TaperedCapsule(0.04f, 0.028f, 0.3f), fur, new Vector3(s * 0.08f, 0.9f, 0.3f), new Vector3(-8f, 0, s * 8f), Vector3.one);
                Mk(v, Ell(0.034f, 0.05f, 0.03f), ember, new Vector3(s * 0.1f, 0.94f, 0.3f), Vector3.zero, Vector3.one); // glowing ear tips
                Mk(v, Ell(0.026f, 0.026f, 0.014f), ember, new Vector3(s * 0.07f, 0.6f, 0.49f), Vector3.zero, Vector3.one);
                var leg = Pivot(v, s < 0 ? "LegL" : "LegR", new Vector3(s * 0.14f, 0.3f, -0.16f));
                Mk(leg, MeshKit.TaperedCapsule(0.07f, 0.04f, 0.26f), fur, Vector3.zero, Vector3.zero, Vector3.one);
                if (s < 0) a.LegL = leg; else a.LegR = leg;
            }
            Mk(v, Ell(0.1f, 0.1f, 0.1f), Skin(new Color(0.8f, 0.72f, 0.68f)), new Vector3(0, 0.42f, -0.46f), Vector3.zero, Vector3.one);
            a.SwingDeg = 34f;
        }

        // ---------------------------------------------------------------- Rusted Arca (a dwarapala guardian gone sour)

        static void Arca(Transform v, ActorAnim a)
        {
            var stone = Rock(new Color(0.78f, 0.55f, 0.42f));
            var dark = Rock(new Color(0.5f, 0.42f, 0.38f));
            var bronze = Art.Metal(new Color(0.55f, 0.36f, 0.18f), 0.45f, 0.8f);
            var eye = Glow(new Color(1f, 0.35f, 0.12f), 2.4f);
            for (int s = -1; s <= 1; s += 2)
            {
                var leg = Pivot(v, s < 0 ? "LegL" : "LegR", new Vector3(s * 0.38f, 1.1f, 0));
                Mk(leg, MeshKit.RoundedBox(new Vector3(0.5f, 1.1f, 0.55f), 0.1f, 4, 1f), dark, new Vector3(0, -0.5f, 0), Vector3.zero, Vector3.one);
                Mk(leg, MeshKit.RoundedBox(new Vector3(0.58f, 0.2f, 0.7f), 0.06f, 3, 1f), bronze, new Vector3(0, -1.0f, 0.06f), Vector3.zero, Vector3.one);
                if (s < 0) a.LegL = leg; else a.LegR = leg;
            }
            Mk(v, MeshKit.RoundedBox(new Vector3(1.4f, 0.4f, 0.8f), 0.12f, 4, 1f), dark, new Vector3(0, 1.2f, 0), Vector3.zero, Vector3.one);
            Mk(v, MeshKit.RoundedBox(new Vector3(1.3f, 1.3f, 0.82f), 0.2f, 5, 1f), stone, new Vector3(0, 1.95f, 0), Vector3.zero, Vector3.one);
            Mk(v, MeshKit.Torus(0.62f, 0.07f, 22, 7), bronze, new Vector3(0, 1.45f, 0), Vector3.zero, new Vector3(1f, 1f, 0.7f));
            Mk(v, Ell(0.2f, 0.2f, 0.2f), Glow(new Color(1f, 0.4f, 0.15f), 1.2f), new Vector3(0, 2.1f, 0.4f), Vector3.zero, new Vector3(1f, 1f, 0.5f)); // chest seam
            Mk(v, MeshKit.RoundedBox(new Vector3(0.72f, 0.72f, 0.62f), 0.14f, 4, 1f), stone, new Vector3(0, 3.0f, 0.02f), Vector3.zero, Vector3.one);
            for (int s = -1; s <= 1; s += 2) // glaring eyes, fangs and a heavy brow
            {
                Mk(v, Ell(0.09f, 0.045f, 0.04f), eye, new Vector3(s * 0.17f, 3.06f, 0.31f), Vector3.zero, Vector3.one);
                Mk(v, MeshKit.RoundedBox(new Vector3(0.28f, 0.07f, 0.1f), 0.02f, 2, 1f), dark, new Vector3(s * 0.17f, 3.17f, 0.3f), new Vector3(0, 0, s * -12f), Vector3.one);
                Mk(v, Cone(0.05f, 0.2f), Art.Mat(new Color(0.9f, 0.86f, 0.76f), 0f, 0.4f), new Vector3(s * 0.12f, 2.78f, 0.31f), new Vector3(180f, 0, 0), Vector3.one);
            }
            Mk(v, MeshKit.Lathe(new[] { new Vector2(0.36f, 0f), new Vector2(0.4f, 0.1f), new Vector2(0.3f, 0.22f), new Vector2(0.14f, 0.34f), new Vector2(0.0005f, 0.5f) }, 16), bronze, new Vector3(0, 3.32f, 0), Vector3.zero, Vector3.one);
            for (int s = -1; s <= 1; s += 2)
            {
                var arm = Pivot(v, s < 0 ? "ArmL" : "ArmR", new Vector3(s * 0.95f, 2.5f, 0));
                Mk(arm, Ell(0.3f, 0.2f, 0.3f), bronze, new Vector3(0, 0.05f, 0), Vector3.zero, Vector3.one);
                Mk(arm, MeshKit.RoundedBox(new Vector3(0.38f, 1.3f, 0.38f), 0.1f, 4, 1f), stone, new Vector3(0, -0.7f, 0), Vector3.zero, Vector3.one);
                Mk(arm, MeshKit.RoundedBox(new Vector3(0.5f, 0.5f, 0.5f), 0.12f, 4, 1f), dark, new Vector3(0, -1.5f, 0.05f), Vector3.zero, Vector3.one);
                if (s > 0) // the gada club
                {
                    Mk(arm, MeshKit.Lathe(new[] { new Vector2(0.07f, -0.3f), new Vector2(0.07f, 0.9f), new Vector2(0.18f, 1.05f), new Vector2(0.24f, 1.5f), new Vector2(0.14f, 1.75f), new Vector2(0.0005f, 1.8f) }, 14), dark, new Vector3(0, -1.5f, 0.35f), new Vector3(70f, 0, 0), Vector3.one);
                    a.ArmR = arm;
                }
                else a.ArmL = arm;
            }
            a.SwingDeg = 16f;
        }

        // ---------------------------------------------------------------- Lattice Kunang (a frightened firefly of freed penjaga)

        static void Kunang(Transform v, ActorAnim a)
        {
            var core = Glow(new Color(1f, 0.96f, 0.5f), 2.6f);
            var orb = Mk(v, Ell(0.2f, 0.2f, 0.2f), core, new Vector3(0, 1.4f, 0), Vector3.zero, Vector3.one);
            Mk(v, Ell(0.46f, 0.46f, 0.46f), Art.Ghost(new Color(0.95f, 1f, 0.5f, 0.2f)), new Vector3(0, 1.4f, 0), Vector3.zero, Vector3.one);
            for (int i = 0; i < 3; i++)
            {
                var ring = Mk(v, MeshKit.Torus(0.42f + i * 0.07f, 0.012f, 26, 6), Glow(Art.Crystal, 1.8f), new Vector3(0, 1.4f, 0), new Vector3(i * 60f, i * 25f, 0), Vector3.one);
                ring.AddComponent<Ambient>().Spin = 70f + i * 25f;
            }
            for (int i = 0; i < 5; i++) // trailing tail of light
                Mk(v, Ell(0.06f - i * 0.009f, 0.06f - i * 0.009f, 0.06f - i * 0.009f), Glow(new Color(0.95f, 0.9f, 0.45f), 1.4f - i * 0.2f), new Vector3(0, 1.32f - i * 0.1f, -0.16f - i * 0.12f), Vector3.zero, Vector3.one);
            Art.PointLight(v, new Vector3(0, 1.4f, 0), new Color(0.95f, 0.95f, 0.5f), 9f, 1.1f);
            a.Bob = 0.28f;
        }

        // ---------------------------------------------------------------- Mangrove Todak (the swordfish of the Singapura legend)

        static void Todak(Transform v, ActorAnim a)
        {
            var skin = Art.Metal(new Color(0.52f, 0.64f, 0.72f), 0.65f, 0.6f);
            var belly = Art.Mat(new Color(0.85f, 0.9f, 0.92f), 0f, 0.5f);
            var fin = Art.Mat(new Color(0.22f, 0.4f, 0.52f), 0f, 0.4f);
            var body = new GameObject("Body").transform;
            body.SetParent(v, false);
            body.localPosition = new Vector3(0, 0.55f, 0);
            body.localEulerAngles = new Vector3(90f, 0, 0); // lathe axis Y -> forward Z
            Mk(body, MeshKit.Lathe(new[] { new Vector2(0.0005f, -1.15f), new Vector2(0.1f, -0.9f), new Vector2(0.27f, -0.4f), new Vector2(0.33f, 0.1f), new Vector2(0.27f, 0.55f), new Vector2(0.14f, 0.88f), new Vector2(0.06f, 1.0f) }, 18), skin, Vector3.zero, Vector3.zero, Vector3.one);
            Mk(v, MeshKit.Lathe(new[] { new Vector2(0.07f, 0f), new Vector2(0.04f, 0.5f), new Vector2(0.0005f, 1.0f) }, 10), Art.Metal(new Color(0.88f, 0.9f, 0.94f), 0.8f, 0.8f), new Vector3(0, 0.55f, 0.9f), new Vector3(90f, 0, 0), Vector3.one); // the sword
            Mk(v, MeshKit.CurvedBlade(0.55f, 0.1f, 0.0f, 0.6f), fin, new Vector3(0, 0.75f, -0.1f), new Vector3(0, 90f, 0), Vector3.one);        // dorsal fin
            Mk(v, MeshKit.CurvedBlade(0.6f, 0.12f, 0.18f, 0.6f), fin, new Vector3(0, 0.55f, -1.05f), new Vector3(0, 90f, 70f), Vector3.one);     // tail
            Mk(v, MeshKit.CurvedBlade(0.6f, 0.12f, -0.18f, 0.6f), fin, new Vector3(0, 0.55f, -1.05f), new Vector3(0, 90f, -70f), Vector3.one);
            for (int s = -1; s <= 1; s += 2)
            {
                Mk(v, Ell(0.05f, 0.06f, 0.05f), Art.Mat(Color.black, 0f, 0.9f), new Vector3(s * 0.22f, 0.65f, 0.55f), Vector3.zero, Vector3.one);
                Mk(v, MeshKit.CurvedBlade(0.34f, 0.08f, s * 0.12f, 0.5f), fin, new Vector3(s * 0.3f, 0.45f, 0.2f), new Vector3(10f, 0, s * -80f), Vector3.one);
            }
            Mk(v, Ell(0.2f, 0.12f, 0.6f), belly, new Vector3(0, 0.38f, 0.05f), Vector3.zero, Vector3.one);
            a.Bob = 0.12f;
        }

        // ---------------------------------------------------------------- Ash Strider

        static void Strider(Transform v, ActorAnim a)
        {
            var feather = Art.Mat(new Color(0.42f, 0.38f, 0.36f), 0f, 0.3f);
            var dark = Art.Mat(new Color(0.20f, 0.17f, 0.16f), 0f, 0.35f);
            var ember = Glow(new Color(1f, 0.45f, 0.1f), 1.6f);
            for (int s = -1; s <= 1; s += 2)
            {
                var leg = Pivot(v, s < 0 ? "LegL" : "LegR", new Vector3(s * 0.2f, 1.35f, 0));
                Mk(leg, MeshKit.TaperedCapsule(0.06f, 0.045f, 0.62f), dark, Vector3.zero, Vector3.zero, Vector3.one);
                var shin = Pivot(leg, "Shin", new Vector3(0, -0.64f, 0));
                Mk(shin, MeshKit.TaperedCapsule(0.045f, 0.035f, 0.6f), dark, Vector3.zero, new Vector3(18f, 0, 0), Vector3.one);
                Mk(shin, MeshKit.RoundedBox(new Vector3(0.14f, 0.04f, 0.3f), 0.015f, 2, 1f), dark, new Vector3(0, -0.66f, 0.1f), Vector3.zero, Vector3.one);
                if (s < 0) { a.LegL = leg; a.KneeL = shin; } else { a.LegR = leg; a.KneeR = shin; }
            }
            Mk(v, Ell(0.34f, 0.3f, 0.55f), feather, new Vector3(0, 1.5f, -0.05f), new Vector3(10f, 0, 0), Vector3.one);
            for (int s = -1; s <= 1; s += 2) Mk(v, MeshKit.CurvedBlade(0.6f, 0.2f, 0.1f, 0.7f), feather, new Vector3(s * 0.3f, 1.62f, -0.1f), new Vector3(100f, 0, s * -70f), Vector3.one); // wing stubs
            Mk(v, MeshKit.TaperedCapsule(0.09f, 0.06f, 0.6f), feather, new Vector3(0, 2.05f, 0.4f), new Vector3(-28f, 0, 0), Vector3.one);                     // neck
            Mk(v, Ell(0.13f, 0.12f, 0.17f), feather, new Vector3(0, 2.4f, 0.65f), Vector3.zero, Vector3.one);
            Mk(v, Cone(0.055f, 0.3f), Art.Mat(new Color(0.9f, 0.72f, 0.2f), 0f, 0.5f), new Vector3(0, 2.38f, 0.85f), new Vector3(90f, 0, 0), Vector3.one);   // beak
            for (int s = -1; s <= 1; s += 2) Mk(v, Ell(0.03f, 0.03f, 0.02f), ember, new Vector3(s * 0.09f, 2.44f, 0.76f), Vector3.zero, Vector3.one);
            for (int i = 0; i < 4; i++) // ember crest
                Mk(v, MeshKit.CurvedBlade(0.34f, 0.04f, 0.2f, 0.4f), ember, new Vector3((i - 1.5f) * 0.045f, 2.5f, 0.55f), new Vector3(-30f - i * 10f, 0, (i - 1.5f) * 10f), Vector3.one);
            Mk(v, MeshKit.CurvedBlade(0.5f, 0.1f, 0.2f, 0.5f), feather, new Vector3(0, 1.5f, -0.5f), new Vector3(125f, 0, 0), Vector3.one);                    // tail
            a.SwingDeg = 38f;
        }

        // ---------------------------------------------------------------- Slag Imp

        static void Imp(Transform v, ActorAnim a)
        {
            var rock = Rock(new Color(0.4f, 0.34f, 0.34f));
            var crack = Glow(new Color(1f, 0.4f, 0.08f), 2.2f);
            Mk(v, Ell(0.3f, 0.34f, 0.26f), rock, new Vector3(0, 0.62f, 0), Vector3.zero, Vector3.one);
            Mk(v, Ell(0.2f, 0.19f, 0.19f), rock, new Vector3(0, 1.1f, 0.05f), Vector3.zero, Vector3.one);
            for (int i = 0; i < 4; i++) Mk(v, MeshKit.CurvedBlade(0.34f, 0.025f, i % 2 == 0 ? 0.08f : -0.08f, 0.2f), crack, new Vector3((i - 1.5f) * 0.1f, 0.5f, 0.24f), new Vector3(0, 0, (i - 1.5f) * 14f), Vector3.one);
            for (int s = -1; s <= 1; s += 2)
            {
                Mk(v, Cone(0.06f, 0.3f), rock, new Vector3(s * 0.13f, 1.22f, 0), new Vector3(0, 0, s * -22f), Vector3.one);
                Mk(v, Ell(0.045f, 0.03f, 0.025f), crack, new Vector3(s * 0.08f, 1.14f, 0.19f), Vector3.zero, Vector3.one);
                var leg = Pivot(v, s < 0 ? "LegL" : "LegR", new Vector3(s * 0.12f, 0.36f, 0));
                Mk(leg, MeshKit.TaperedCapsule(0.075f, 0.05f, 0.28f), rock, Vector3.zero, Vector3.zero, Vector3.one);
                if (s < 0) a.LegL = leg; else a.LegR = leg;
                var arm = Pivot(v, s < 0 ? "ArmL" : "ArmR", new Vector3(s * 0.36f, 0.85f, 0));
                Mk(arm, MeshKit.TaperedCapsule(0.07f, 0.05f, 0.4f), rock, Vector3.zero, Vector3.zero, Vector3.one);
                if (s > 0) { Mk(arm, Ell(0.13f, 0.13f, 0.13f), crack, new Vector3(0, -0.5f, 0.15f), Vector3.zero, Vector3.one).AddComponent<Ambient>().PulseAmp = 0.16f; a.ArmR = arm; } else a.ArmL = arm;
            }
            Art.PointLight(v, new Vector3(0, 0.8f, 0), new Color(1f, 0.5f, 0.15f), 6f, 0.7f);
            a.Bob = 0.05f;
        }

        // ---------------------------------------------------------------- Magma Boar

        static void Boar(Transform v, ActorAnim a)
        {
            var hide = Gravel(new Color(0.36f, 0.3f, 0.3f));
            var lava = Glow(new Color(1f, 0.4f, 0.07f), 1.9f);
            Mk(v, Ell(0.55f, 0.52f, 0.9f), hide, new Vector3(0, 0.88f, -0.05f), Vector3.zero, Vector3.one);
            Mk(v, Ell(0.38f, 0.36f, 0.4f), hide, new Vector3(0, 0.88f, 0.85f), Vector3.zero, Vector3.one);
            Mk(v, Ell(0.16f, 0.14f, 0.2f), Skin(new Color(0.2f, 0.16f, 0.16f)), new Vector3(0, 0.78f, 1.2f), Vector3.zero, Vector3.one);
            for (int i = 0; i < 6; i++) Mk(v, Cone(0.08f, 0.26f), hide, new Vector3(0, 1.36f - Mathf.Abs(i - 2.5f) * 0.04f, 0.5f - i * 0.28f), new Vector3(-10f, 0, 0), Vector3.one); // bristle ridge
            Mk(v, MeshKit.RoundedBox(new Vector3(0.1f, 0.05f, 1.35f), 0.02f, 2, 1f), lava, new Vector3(0, 1.38f, 0.1f), Vector3.zero, Vector3.one);
            for (int s = -1; s <= 1; s += 2)
            {
                Mk(v, MeshKit.CurvedBlade(0.42f, 0.08f, s * 0.12f, 0.5f), lava, new Vector3(s * 0.2f, 0.72f, 1.28f), new Vector3(-100f, 0, s * 12f), Vector3.one);
                Mk(v, Ell(0.04f, 0.04f, 0.03f), lava, new Vector3(s * 0.16f, 1.02f, 1.12f), Vector3.zero, Vector3.one);
                for (int l = 0; l < 2; l++)
                {
                    var leg = Pivot(v, (s < 0 ? "LegL" : "LegR") + (l == 0 ? "" : "b"), new Vector3(s * 0.34f, 0.52f, l == 0 ? 0.55f : -0.5f));
                    Mk(leg, MeshKit.TaperedCapsule(0.12f, 0.07f, 0.4f), hide, Vector3.zero, Vector3.zero, Vector3.one);
                    if (l == 0) { if (s < 0) a.LegL = leg; else a.LegR = leg; }
                }
            }
            a.SwingDeg = 28f;
        }

        // ---------------------------------------------------------------- Slag Colossus

        static void Colossus(Transform v, ActorAnim a)
        {
            var rock = Rock(new Color(0.42f, 0.36f, 0.36f));
            var dark = Rock(new Color(0.25f, 0.22f, 0.22f));
            var lava = Glow(new Color(1f, 0.36f, 0.05f), 2.4f);
            for (int s = -1; s <= 1; s += 2)
            {
                var leg = Pivot(v, s < 0 ? "LegL" : "LegR", new Vector3(s * 1.1f, 2.4f, 0));
                Mk(leg, MeshKit.RoundedBox(new Vector3(1.5f, 2.5f, 1.6f), 0.3f, 5, 1f), rock, new Vector3(0, -1.2f, 0), Vector3.zero, Vector3.one);
                Mk(leg, MeshKit.RoundedBox(new Vector3(1.8f, 0.5f, 2.2f), 0.2f, 4, 1f), dark, new Vector3(0, -2.4f, 0.2f), Vector3.zero, Vector3.one);
                for (int i = 0; i < 3; i++) Mk(leg, MeshKit.CurvedBlade(0.9f, 0.1f, 0.1f, 0.3f), lava, new Vector3(-0.3f + i * 0.3f, -2.0f, 0.82f), new Vector3(0, 0, 0), Vector3.one);
                if (s < 0) a.LegL = leg; else a.LegR = leg;
            }
            Mk(v, MeshKit.RoundedBox(new Vector3(3.9f, 3.4f, 2.7f), 0.5f, 6, 1f), rock, new Vector3(0, 4.0f, 0), Vector3.zero, Vector3.one);
            Mk(v, MeshKit.RoundedBox(new Vector3(3.2f, 1.2f, 2.3f), 0.35f, 4, 1f), dark, new Vector3(0, 2.4f, 0), Vector3.zero, Vector3.one);
            var core = Mk(v, Ell(0.75f, 0.75f, 0.4f), lava, new Vector3(0, 4.2f, 1.3f), Vector3.zero, Vector3.one);
            core.AddComponent<Ambient>().PulseAmp = 0.12f;
            for (int i = 0; i < 6; i++) Mk(v, MeshKit.CurvedBlade(1.4f, 0.07f, i % 2 == 0 ? 0.2f : -0.2f, 0.3f), lava, new Vector3((i - 2.5f) * 0.55f, 3.2f, 1.36f), new Vector3(0, 0, (i - 2.5f) * 8f), Vector3.one);
            Mk(v, MeshKit.RoundedBox(new Vector3(1.9f, 1.4f, 1.7f), 0.4f, 5, 1f), rock, new Vector3(0, 6.2f, 0.1f), Vector3.zero, Vector3.one);
            for (int s = -1; s <= 1; s += 2)
            {
                Mk(v, Ell(0.34f, 0.2f, 0.12f), lava, new Vector3(s * 0.45f, 6.3f, 0.9f), Vector3.zero, Vector3.one);
                Mk(v, Cone(0.28f, 1.3f), dark, new Vector3(s * 0.75f, 6.7f, 0), new Vector3(0, 0, s * -18f), Vector3.one);
                var arm = Pivot(v, s < 0 ? "ArmL" : "ArmR", new Vector3(s * 2.45f, 5.2f, 0));
                Mk(arm, Ell(0.95f, 0.8f, 0.95f), dark, Vector3.zero, Vector3.zero, Vector3.one);
                Mk(arm, MeshKit.RoundedBox(new Vector3(1.2f, 3.0f, 1.2f), 0.3f, 4, 1f), rock, new Vector3(0, -1.7f, 0.2f), Vector3.zero, Vector3.one);
                Mk(arm, MeshKit.RoundedBox(new Vector3(1.8f, 1.5f, 1.8f), 0.4f, 4, 1f), dark, new Vector3(0, -3.5f, 0.3f), Vector3.zero, Vector3.one);
                if (s < 0) a.ArmL = arm; else a.ArmR = arm;
            }
            Art.PointLight(v, new Vector3(0, 4f, 2.5f), new Color(1f, 0.45f, 0.12f), 40f, 2.2f);
            a.SwingDeg = 14f;
        }
    }
}
