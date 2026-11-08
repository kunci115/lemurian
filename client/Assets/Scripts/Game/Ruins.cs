using UnityEngine;

namespace Lemurian
{
    /// Detailed stonework for the Unfinished Ring and Dwadasa: lathe pillars with plinth, fluting bands,
    /// rune collar and a bracketed capital, broken stumps with jagged tops, and carved lintels.
    public static class Ruins
    {
        static Mesh _full;

        static Mesh Shaft()
        {
            if (_full != null) return _full;
            var p = new System.Collections.Generic.List<Vector2>
            {
                new Vector2(1.00f, 0f), new Vector2(1.00f, 0.35f), new Vector2(0.80f, 0.40f),      // plinth
                new Vector2(0.80f, 0.55f), new Vector2(0.64f, 0.62f),                                // base moulding
            };
            // Shaft with gentle entasis (swell) and 12 flute-like undulations folded into radius.
            for (int i = 0; i <= 14; i++)
            {
                float t = i / 14f;
                float r = Mathf.Lerp(0.62f, 0.50f, t) + Mathf.Sin(t * Mathf.PI) * 0.035f + ((i % 2 == 0) ? 0.012f : 0f);
                p.Add(new Vector2(r, 0.62f + t * 5.6f));
            }
            p.Add(new Vector2(0.58f, 6.3f)); p.Add(new Vector2(0.58f, 6.45f));                    // collar
            p.Add(new Vector2(0.78f, 6.55f)); p.Add(new Vector2(0.96f, 6.85f));                    // capital flare
            p.Add(new Vector2(1.00f, 7.20f)); p.Add(new Vector2(0.001f, 7.20f));                   // abacus top
            _full = MeshKit.Lathe(p.ToArray(), 16, 1f, "RuinPillar");
            return _full;
        }

        /// A standing or broken pillar. Height is 7.2 m when whole (scaled by `scale`).
        public static GameObject Pillar(Transform parent, Vector3 pos, bool broken, int seed, Material stone, Material rune, float scale = 1f)
        {
            var root = new GameObject("Pillar").transform;
            root.SetParent(parent, false);
            root.localPosition = pos;
            var rng = new System.Random(seed);
            if (!broken)
            {
                Armor.Mk(root, Shaft(), stone, Vector3.zero, Vector3.zero, 1f).transform.localScale = Vector3.one * scale;
                // Glowing rune band around the collar and four bracket corbels under the abacus.
                var band = Armor.Mk(root, MeshKit.Torus(0.60f, 0.045f, 18, 6), rune, new Vector3(0, 6.38f * scale, 0), Vector3.zero, 1f);
                band.transform.localScale = Vector3.one * scale;
                for (int i = 0; i < 4; i++)
                {
                    var c = Armor.Mk(root, MeshKit.RoundedBox(new Vector3(0.28f, 0.5f, 0.5f), 0.05f), stone,
                        Quaternion.Euler(0, i * 90f, 0) * new Vector3(0.78f * scale, 6.75f * scale, 0), new Vector3(0, i * 90f, 0), 1f);
                    c.transform.localScale = Vector3.one * scale;
                }
            }
            else
            {
                // Stump: shaft cut at random height by a lathe that ends in an uneven lip, plus fallen drum.
                float cut = 0.25f + (float)rng.NextDouble() * 0.55f;
                var prof = new System.Collections.Generic.List<Vector2>
                { new Vector2(1.00f, 0f), new Vector2(1.00f, 0.35f), new Vector2(0.80f, 0.40f), new Vector2(0.80f, 0.55f), new Vector2(0.64f, 0.62f) };
                float top = 0.62f + cut * 5.6f;
                for (int i = 0; i <= 8; i++) { float t = i / 8f * cut; prof.Add(new Vector2(Mathf.Lerp(0.62f, 0.50f, t) , 0.62f + t * 5.6f)); }
                prof.Add(new Vector2(0.44f, top + 0.08f)); prof.Add(new Vector2(0.30f, top + 0.02f)); prof.Add(new Vector2(0.001f, top + 0.12f));
                Armor.Mk(root, MeshKit.Lathe(prof.ToArray(), 12, 1f, "Stump"), stone, Vector3.zero, new Vector3((float)rng.NextDouble() * 4 - 2, 0, (float)rng.NextDouble() * 4 - 2), 1f).transform.localScale = Vector3.one * scale;
                // Fallen drum with a faint rune ring.
                var drum = MeshKit.Lathe(new[] { new Vector2(0.52f, 0f), new Vector2(0.55f, 0.1f), new Vector2(0.52f, 1.1f), new Vector2(0.001f, 1.1f) }, 12, 1f, "Drum");
                float ang = (float)rng.NextDouble() * 360f;
                var d = Armor.Mk(root, drum, stone, Quaternion.Euler(0, ang, 0) * new Vector3(2.2f * scale, 0.5f, 0), new Vector3(0, ang, 90f), 1f);
                d.transform.localScale = Vector3.one * scale;
            }
            return root.gameObject;
        }

        /// Carved lintel between two pillar tops: a rounded beam with a rune strip along its upper face.
        public static void Lintel(Transform parent, Vector3 a, Vector3 b, Material stone, Material rune)
        {
            var mid = (a + b) * 0.5f; var d = b - a; float len = d.magnitude;
            var rot = Quaternion.LookRotation(d, Vector3.up);
            var beam = Armor.Mk(parent, MeshKit.RoundedBox(new Vector3(1.0f, 0.8f, len), 0.12f), stone, mid, Vector3.zero, 1f);
            beam.transform.localRotation = rot;
            var strip = Armor.Mk(parent, MeshKit.RoundedBox(new Vector3(0.18f, 0.06f, len * 0.9f), 0.02f), rune, mid + Vector3.up * 0.42f, Vector3.zero, 1f);
            strip.transform.localRotation = rot;
        }

        /// Ruined meru shrine: stepped plinth, then tiers of wall drum + flared concave roof, shrinking upward, with a finial.
        public static void Meru(Transform parent, Vector3 pos, int tiers, float baseR, Material stone, Material roof, Material rune)
        {
            var root = new GameObject("Meru").transform;
            root.SetParent(parent, false);
            root.localPosition = pos;
            float y = 0f;
            for (int s = 0; s < 3; s++)
            {
                float w = baseR * (1.9f - s * 0.22f);
                Armor.Mk(root, MeshKit.RoundedBox(new Vector3(w, 0.5f, w), 0.1f), stone, new Vector3(0, y + 0.25f, 0), new Vector3(0, s * 8f, 0), 1f);
                y += 0.5f;
            }
            for (int t = 0; t < tiers; t++)
            {
                float r = baseR * (1f - t * 0.17f);
                float wall = 1.1f - t * 0.05f;
                float drumR = r * (0.72f + t * 0.01f);
                var drum = MeshKit.Lathe(new[] { new Vector2(drumR, 0f), new Vector2(drumR * 1.04f, 0.1f), new Vector2(drumR * 0.98f, wall), new Vector2(drumR * 0.001f, wall) }, 12, 1f, "MeruWall");
                Armor.Mk(root, drum, stone, new Vector3(0, y, 0), new Vector3(0, t * 12f, 0), 1f);
                // Rune lintel ring under the eave.
                Armor.Mk(root, MeshKit.Torus(drumR, 0.05f, 20, 6), rune, new Vector3(0, y + wall - 0.05f, 0), Vector3.zero, 1f);
                y += wall;
                var eave = MeshKit.Lathe(new[]
                {
                    new Vector2(r * 1.04f, 0f), new Vector2(r * 0.96f, 0.06f), new Vector2(r * 0.78f, 0.18f),
                    new Vector2(r * 0.52f, 0.46f), new Vector2(r * 0.28f, 0.86f), new Vector2(0.001f, 1.20f)
                }, 14, 1f, "MeruRoof");
                Armor.Mk(root, eave, roof, new Vector3(0, y, 0), new Vector3(0, t * 12f, 0), 1f);
                // Ribs down the pitch and a heavier rim: a bare lathe reads as a cone, ribs make it a roof.
                Armor.Mk(root, MeshKit.Torus(r * 1.03f, 0.045f, 24, 5), roof, new Vector3(0, y + 0.01f, 0), Vector3.zero, 1f);
                Armor.Mk(root, MeshKit.Torus(r * 0.76f, 0.03f, 22, 5), roof, new Vector3(0, y + 0.20f, 0), Vector3.zero, 1f);
                for (int k = 0; k < 8; k++)
                {
                    float a = (k * 45f + t * 12f) * Mathf.Deg2Rad;
                    var out3 = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    // Three short segments down the pitch, so the rib follows the concave curve instead of cutting
                    // across it as one straight rod would.
                    var pts = new[]
                    {
                        out3 * (r * 1.05f) + Vector3.up * (y + 0.05f), out3 * (r * 0.74f) + Vector3.up * (y + 0.28f),
                        out3 * (r * 0.48f) + Vector3.up * (y + 0.56f), out3 * (r * 0.26f) + Vector3.up * (y + 0.95f)
                    };
                    for (int s = 0; s < 3; s++)
                        Rod(root, pts[s], pts[s + 1], 0.06f - s * 0.012f, 0.045f - s * 0.012f, roof);
                }
                y += 0.95f;
            }
            Armor.Mk(root, MeshKit.Lathe(new[] { new Vector2(0.001f, 0f), new Vector2(0.14f, 0.05f), new Vector2(0.06f, 0.5f), new Vector2(0.1f, 0.7f), new Vector2(0.001f, 1.1f) }, 8, 1f, "Finial"), rune, new Vector3(0, y, 0), Vector3.zero, 1f);
        }

        /// Canvas tent: low wall drum, concave peaked canopy, door flap, trim band, finial pole and guy ropes.
        public static void Tent(Transform parent, Vector3 pos, float radius, float height, Material cloth, Material trim, Material wood, float yaw)
        {
            var root = new GameObject("Tent").transform;
            root.SetParent(parent, false);
            root.localPosition = pos;
            root.localEulerAngles = new Vector3(0, yaw, 0);
            float wall = height * 0.28f;
            var prof = new[]
            {
                new Vector2(radius, 0f), new Vector2(radius * 0.98f, wall * 0.9f), new Vector2(radius * 0.92f, wall),
                new Vector2(radius * 0.72f, wall + (height - wall) * 0.3f), new Vector2(radius * 0.42f, wall + (height - wall) * 0.62f),
                new Vector2(radius * 0.16f, wall + (height - wall) * 0.88f), new Vector2(0.001f, height)
            };
            Armor.Mk(root, MeshKit.Lathe(prof, 10, 1f, "Canopy"), cloth, Vector3.zero, Vector3.zero, 1f);
            Armor.Mk(root, MeshKit.Torus(radius * 0.95f, 0.07f, 22, 6), trim, new Vector3(0, wall, 0), Vector3.zero, 1f);
            Armor.Mk(root, MeshKit.Torus(radius * 0.99f, 0.06f, 22, 6), trim, new Vector3(0, 0.05f, 0), Vector3.zero, 1f);
            // Door flap on +Z, dark opening framed by two pegs.
            Armor.Mk(root, MeshKit.RoundedBox(new Vector3(radius * 0.5f, wall * 1.6f, 0.08f), 0.03f), Art.Mat(new Color(0.07f, 0.05f, 0.05f)), new Vector3(0, wall * 0.8f, radius * 0.93f), new Vector3(-8f, 0, 0), 1f);
            Armor.Mk(root, MeshKit.Lathe(new[] { new Vector2(0.001f, 0f), new Vector2(0.05f, 0.02f), new Vector2(0.03f, 0.9f), new Vector2(0.001f, 1.0f) }, 6, 1f, "TentPole"), wood, new Vector3(0, height - 0.05f, 0), Vector3.zero, 1f);
            // Sewn gores and a pennant: five dark ribs down the alternate seams read as stitched panels, and the
            // pole flies a small cloth pennant so the tent has a silhouette against the sky.
            var seam = Art.Mat(new Color(0.12f, 0.10f, 0.09f), 0f, 0.3f);
            // The ribs follow the canopy's own profile vertices, pushed a little proud, so each lies flat on the cloth.
            var gore = new Vector2[prof.Length - 1];
            for (int j = 0; j < gore.Length; j++) gore[j] = new Vector2(prof[j].x * 1.015f, j == 0 ? 0.01f : prof[j].y);
            for (int k = 0; k < 5; k++)
            {
                float a = (k * 72f + 36f) * Mathf.Deg2Rad;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                for (int j = 0; j < gore.Length - 1; j++)
                {
                    var low = dir * gore[j].x + Vector3.up * gore[j].y;
                    var high = dir * gore[j + 1].x + Vector3.up * gore[j + 1].y;
                    var rib = Armor.Mk(root, MeshKit.TaperedCapsule(0.016f, 0.020f, (high - low).magnitude, 5, 1), seam, high, Vector3.zero, 1f);
                    rib.transform.localRotation = Quaternion.FromToRotation(Vector3.up, high - low);
                    // A rib hugging the canvas catches shadow acne from the canopy it sits on; it only needs to read as a seam.
                    var mr = rib.GetComponent<MeshRenderer>(); if (mr != null) { mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false; }
                }
            }
            Armor.Mk(root, MeshKit.RoundedBox(new Vector3(0.42f, 0.16f, 0.02f), 0.01f), trim, new Vector3(0.22f, height + 0.55f, 0f), new Vector3(0f, 0f, 8f), 1f);
            for (int k = 0; k < 4; k++)
            {
                float a = (k * 90f + 45f) * Mathf.Deg2Rad;
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var top = dir * radius * 0.6f + Vector3.up * (wall + (height - wall) * 0.45f);
                var foot = dir * radius * 1.45f + Vector3.up * 0.05f;
                var d = foot - top;
                var rope = Armor.Mk(root, MeshKit.TaperedCapsule(0.018f, 0.018f, d.magnitude, 5, 1), trim, (top + foot) * 0.5f, Vector3.zero, 1f);
                rope.transform.localRotation = Quaternion.FromToRotation(Vector3.up, d);
                Armor.Mk(root, MeshKit.TaperedCapsule(0.05f, 0.03f, 0.35f, 6, 1), wood, foot, new Vector3(20f, 0, 0), 1f);
            }
        }

        /// A carved panel set into a wall face: a stone border standing proud, a shadowed recess inside and a
        /// diamond medallion between two leaf bars. `facing` is the outward direction of the wall.
        public static void Relief(Transform parent, Vector3 pos, Vector3 facing, float w, float h, Material stone, Material shade)
        {
            var panel = new GameObject("Relief").transform;
            panel.SetParent(parent, false);
            panel.localPosition = pos;
            panel.localRotation = Quaternion.LookRotation(facing, Vector3.up);
            float bw = 0.12f;
            // Border: four bars proud of the wall, which cast the shadow line that makes the carve read at a distance.
            Armor.Mk(panel, MeshKit.RoundedBox(new Vector3(w, bw, 0.1f), 0.03f), stone, new Vector3(0, h * 0.5f - bw * 0.5f, 0.05f), Vector3.zero, 1f);
            Armor.Mk(panel, MeshKit.RoundedBox(new Vector3(w, bw, 0.1f), 0.03f), stone, new Vector3(0, -h * 0.5f + bw * 0.5f, 0.05f), Vector3.zero, 1f);
            Armor.Mk(panel, MeshKit.RoundedBox(new Vector3(bw, h, 0.1f), 0.03f), stone, new Vector3(-w * 0.5f + bw * 0.5f, 0f, 0.05f), Vector3.zero, 1f);
            Armor.Mk(panel, MeshKit.RoundedBox(new Vector3(bw, h, 0.1f), 0.03f), stone, new Vector3(w * 0.5f - bw * 0.5f, 0f, 0.05f), Vector3.zero, 1f);
            // Recessed field.
            Armor.Mk(panel, MeshKit.RoundedBox(new Vector3(w - bw * 2f, h - bw * 2f, 0.04f), 0.02f), shade, new Vector3(0, 0, 0.02f), Vector3.zero, 1f);
            // Medallion and two leaf bars on the dark field.
            float m = Mathf.Min(w, h) * 0.26f;
            Armor.Mk(panel, MeshKit.RoundedBox(new Vector3(m, m, 0.06f), 0.02f), stone, new Vector3(0, 0, 0.055f), new Vector3(0, 0, 45f), 1f);
            for (int s = -1; s <= 1; s += 2)
                Armor.Mk(panel, MeshKit.RoundedBox(new Vector3(m * 0.4f, h * 0.44f, 0.05f), 0.03f), stone,
                    new Vector3(s * w * 0.28f, 0, 0.05f), new Vector3(0, 0, -s * 10f), 1f);
        }

        /// A temple doorway: a shadowed opening framed by jambs and a lintel, a corbelled crown above, a worn
        /// threshold step, and a guardian relief in each flank. Set into the +Z face of a wall.
        public static void Doorway(Transform parent, Vector3 pos, float ow, float oh, float wallZ, Material stone, Material trim, Material shade)
        {
            var d = new GameObject("Doorway").transform;
            d.SetParent(parent, false);
            d.localPosition = pos;
            Armor.Mk(d, MeshKit.RoundedBox(new Vector3(ow, oh, 0.06f), 0.02f), shade, new Vector3(0, oh * 0.5f, wallZ + 0.01f), Vector3.zero, 1f);
            // Jambs, lintel and a corbelled crown that steps out over the door.
            Armor.Mk(d, MeshKit.RoundedBox(new Vector3(0.18f, oh + 0.2f, 0.22f), 0.04f), stone, new Vector3(-ow * 0.5f - 0.09f, (oh + 0.2f) * 0.5f, wallZ + 0.08f), Vector3.zero, 1f);
            Armor.Mk(d, MeshKit.RoundedBox(new Vector3(0.18f, oh + 0.2f, 0.22f), 0.04f), stone, new Vector3(ow * 0.5f + 0.09f, (oh + 0.2f) * 0.5f, wallZ + 0.08f), Vector3.zero, 1f);
            Armor.Mk(d, MeshKit.RoundedBox(new Vector3(ow + 0.5f, 0.2f, 0.26f), 0.04f), stone, new Vector3(0, oh + 0.16f, wallZ + 0.1f), Vector3.zero, 1f);
            Armor.Mk(d, MeshKit.RoundedBox(new Vector3(ow + 0.8f, 0.16f, 0.34f), 0.04f), stone, new Vector3(0, oh + 0.3f, wallZ + 0.14f), Vector3.zero, 1f);
            Armor.Mk(d, MeshKit.RoundedBox(new Vector3(ow + 0.42f, 0.07f, 0.3f), 0.02f), trim, new Vector3(0, oh + 0.23f, wallZ + 0.12f), Vector3.zero, 1f);
            // Threshold, worn and wider than the opening.
            Armor.Mk(d, MeshKit.RoundedBox(new Vector3(ow + 0.9f, 0.16f, 0.7f), 0.05f), stone, new Vector3(0, 0.08f, wallZ + 0.3f), Vector3.zero, 1f);
            // Guardians either side, watching the approach.
            for (int s = -1; s <= 1; s += 2)
                Relief(d, new Vector3(s * (ow * 0.5f + 0.55f), oh * 0.62f, wallZ), Vector3.forward, 0.42f, 0.9f, stone, shade);
        }

        /// An open gateway: stepped jambs, a corbelled lintel with a row of carved studs, and a worn threshold. No
        /// door leaf, so a hall or a pier can be entered through carved stone rather than a plain gap. Faces +Z.
        public static GameObject Gateway(Transform parent, Vector3 pos, float ow, float oh, Material stone, Material trim)
        {
            var d = new GameObject("Gateway").transform;
            d.SetParent(parent, false);
            d.localPosition = pos;
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * (ow * 0.5f + 0.16f);
                // Plinth, jamb and capital are separate courses, each stepping in, so the gate has a moulded profile.
                Armor.Mk(d, MeshKit.RoundedBox(new Vector3(0.54f, 0.26f, 0.64f), 0.04f), stone, new Vector3(x, 0.13f, 0), Vector3.zero, 1f);
                Armor.Mk(d, MeshKit.RoundedBox(new Vector3(0.40f, oh - 0.5f, 0.50f), 0.04f), stone, new Vector3(x, 0.26f + (oh - 0.5f) * 0.5f, 0), Vector3.zero, 1f);
                Armor.Mk(d, MeshKit.RoundedBox(new Vector3(0.50f, 0.24f, 0.58f), 0.04f), trim, new Vector3(x, oh - 0.12f, 0), Vector3.zero, 1f);
            }
            float lw = ow + 0.96f;
            Armor.Mk(d, MeshKit.RoundedBox(new Vector3(lw, 0.34f, 0.52f), 0.04f), stone, new Vector3(0, oh + 0.17f, 0), Vector3.zero, 1f);
            // Corbelled crown, then a thin trim capping it; the oversail is what throws the shadow line.
            Armor.Mk(d, MeshKit.RoundedBox(new Vector3(lw + 0.36f, 0.20f, 0.66f), 0.05f), stone, new Vector3(0, oh + 0.44f, 0), Vector3.zero, 1f);
            Armor.Mk(d, MeshKit.RoundedBox(new Vector3(lw + 0.16f, 0.08f, 0.60f), 0.03f), trim, new Vector3(0, oh + 0.58f, 0), Vector3.zero, 1f);
            // Frieze of diamond studs across the lintel face.
            int n = Mathf.Max(3, Mathf.RoundToInt(lw / 0.72f));
            for (int i = 0; i < n; i++)
            {
                float x = Mathf.Lerp(-lw * 0.5f + 0.45f, lw * 0.5f - 0.45f, i / (float)(n - 1));
                Armor.Mk(d, MeshKit.RoundedBox(new Vector3(0.22f, 0.22f, 0.06f), 0.02f), trim, new Vector3(x, oh + 0.17f, 0.27f), new Vector3(0, 0, 45f), 1f);
            }
            Armor.Mk(d, MeshKit.RoundedBox(new Vector3(ow + 1.1f, 0.18f, 0.9f), 0.05f), stone, new Vector3(0, 0.09f, 0.28f), Vector3.zero, 1f);
            return d.gameObject;
        }

        /// Candi-style tower half: moulded tiers (base lip, body, cornice), carved reliefs on every face, a temple
        /// doorway in the ground tier, corner pilasters, and a bell finial.
        public static GameObject Candi(Transform parent, Vector3 pos, float w, float d, int tiers, float tierH, float shrink, Material stone, Material trim, Material cap)
        {
            var g = new GameObject("Candi");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            var niche = Art.Mat(new Color(0.06f, 0.05f, 0.06f));      // the doorway's dark
            var recess = Art.Mat(new Color(0.15f, 0.13f, 0.12f));     // shadowed stone behind a relief, not a hole
            float cw = w, cd = d, y = 0f;
            for (int i = 0; i < tiers; i++)
            {
                float wb = cw, db = cd;
                float bodyH = tierH - 0.3f, bodyY = y + 0.16f + bodyH * 0.5f;
                Armor.Mk(g.transform, MeshKit.RoundedBox(new Vector3(wb + 0.3f, 0.16f, db + 0.3f), 0.05f, 3, 1f / 3f), stone, new Vector3(0, y + 0.08f, 0), Vector3.zero, 1f);          // base moulding
                Armor.Mk(g.transform, MeshKit.RoundedBox(new Vector3(wb, bodyH, db), 0.06f, 3, 1f / 3f), stone, new Vector3(0, bodyY, 0), Vector3.zero, 1f);
                Armor.Mk(g.transform, MeshKit.RoundedBox(new Vector3(wb + 0.22f, 0.14f, db + 0.22f), 0.05f, 3, 1f / 3f), trim, new Vector3(0, y + tierH - 0.42f, 0), Vector3.zero, 1f); // cornice band, set into the wall so the tier top stays stone
                // Corner pilasters: a thin vertical bar at each edge, proud of both faces, so the tier has a frame.
                for (int sx = -1; sx <= 1; sx += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                        Armor.Mk(g.transform, MeshKit.RoundedBox(new Vector3(0.16f, bodyH, 0.16f), 0.04f), stone,
                            new Vector3(sx * (wb * 0.5f - 0.02f), bodyY, sz * (db * 0.5f - 0.02f)), Vector3.zero, 1f);
                // Carved panels mark every face, in a row along wide walls like true temple reliefs. Panels keep a
                // readable size, so a 16 m wall carries six of them instead of one stretched band.
                float pw = Mathf.Clamp(Mathf.Min(wb, db) * 0.32f, 0.5f, 1.6f), ph = bodyH * 0.54f;
                float doorW = Mathf.Min(Mathf.Min(wb, db) * 0.24f, 1.3f);
                int nx = Mathf.Max(1, Mathf.FloorToInt(wb / 2.4f)), nz = Mathf.Max(1, Mathf.FloorToInt(db / 2.4f));
                for (int k = 0; k < nx; k++)
                {
                    float px = nx == 1 ? 0f : Mathf.Lerp(-wb * 0.5f + pw, wb * 0.5f - pw, k / (float)(nx - 1));
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        // The ground tier's front is the doorway; panels crowd in only clear of it.
                        if (i == 0 && sz > 0 && Mathf.Abs(px) < doorW * 0.5f + pw * 0.7f) continue;
                        Relief(g.transform, new Vector3(px, bodyY, sz * db * 0.5f), sz > 0 ? Vector3.forward : Vector3.back, pw, ph, stone, recess);
                    }
                }
                for (int k = 0; k < nz; k++)
                {
                    float pz = nz == 1 ? 0f : Mathf.Lerp(-db * 0.5f + pw, db * 0.5f - pw, k / (float)(nz - 1));
                    for (int sx = -1; sx <= 1; sx += 2)
                        Relief(g.transform, new Vector3(sx * wb * 0.5f, bodyY, pz), sx > 0 ? Vector3.right : Vector3.left, pw, ph, stone, recess);
                }
                if (i == 0) Doorway(g.transform, Vector3.zero, doorW, tierH * 0.78f, db * 0.5f, stone, trim, niche);
                y += tierH;
                cw = Mathf.Max(0.8f, cw - shrink); cd = Mathf.Max(0.7f, cd - shrink * (d / w));
            }
            var bell = MeshKit.Lathe(new[]
            {
                new Vector2(0.001f, 0f), new Vector2(cw * 0.5f, 0f), new Vector2(cw * 0.55f, 0.12f), new Vector2(cw * 0.48f, 0.4f),
                new Vector2(cw * 0.32f, 0.85f), new Vector2(cw * 0.12f, 1.3f), new Vector2(cw * 0.05f, 1.55f), new Vector2(0.001f, 1.9f)
            }, 14, 1f, "CandiBell");
            Armor.Mk(g.transform, bell, cap, new Vector3(0, y, 0), Vector3.zero, 1f);
            return g;
        }

        /// A tapered pole running exactly from `a` to `b`, radius rA at `a` and rB at `b`. MeshKit's capsule is built
        /// from its top down, so the object is placed at `b` and turned to point at `a`; placing one at the midpoint
        /// would hang half of it out past the intended end.
        static GameObject Rod(Transform parent, Vector3 a, Vector3 b, float rA, float rB, Material m)
        {
            var d = b - a;
            var rod = Armor.Mk(parent, MeshKit.TaperedCapsule(rB, rA, d.magnitude, 5, 1), m, b, Vector3.zero, 1f);
            rod.transform.localRotation = Quaternion.FromToRotation(Vector3.up, b - a);
            return rod;
        }

        /// Balinese hall roof: tiers of pyramid capped by eave boards, ridge poles down each hip and upswept corner
        /// tips. A bare pyramid reads as a tent; the ridges give it the carved, layered silhouette of a meru.
        public static GameObject TieredRoof(Transform parent, Vector3 pos, float w, float d, int tiers, float tierH, float rise, Material roof, Material trim)
        {
            var g = new GameObject("TieredRoof").transform;
            g.SetParent(parent, false);
            g.localPosition = pos;
            for (int t = 0; t < tiers; t++)
            {
                float tw = w * (1f - t * 0.22f), td = d * (1f - t * 0.22f), y = t * rise;
                Art.Pyramid(g, new Vector3(0, y, 0), tw, td, tierH, roof);
                // Eave board, proud of the base so the tier separates from the one below.
                Armor.Mk(g, MeshKit.RoundedBox(new Vector3(tw + 0.55f, 0.18f, td + 0.55f), 0.05f), trim, new Vector3(0, y + 0.02f, 0), Vector3.zero, 1f);
                var apex = new Vector3(0, y + tierH, 0);
                for (int sx = -1; sx <= 1; sx += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        var corner = new Vector3(sx * tw * 0.5f, y, sz * td * 0.5f);
                        // Hip ridge from the corner to the apex.
                        Rod(g, corner, apex, 0.09f, 0.04f, roof);
                        // Upswept tip: the corner lifts out and up past the eave.
                        var tipDir = new Vector3(sx, 0f, sz).normalized;
                        var t0 = corner + tipDir * 0.12f + Vector3.up * 0.06f;
                        var t1 = corner + tipDir * 0.75f + Vector3.up * 0.55f;
                        Rod(g, t0, t1, 0.09f, 0.02f, trim);
                    }
            }
            return g.gameObject;
        }

        /// Flared concave roof (joglo/meru eave) of radius r and height h.
        public static GameObject Roof(Transform parent, Vector3 pos, float r, float h, Material m, int seg = 12)
        {
            var mesh = MeshKit.Lathe(new[]
            {
                new Vector2(r, 0f), new Vector2(r * 0.92f, h * 0.06f), new Vector2(r * 0.7f, h * 0.18f),
                new Vector2(r * 0.45f, h * 0.45f), new Vector2(r * 0.22f, h * 0.78f), new Vector2(0.001f, h)
            }, seg, 1f, "Roof");
            return Armor.Mk(parent, mesh, m, pos, Vector3.zero, 1f);
        }

        /// Turned wooden post with base and capital blocks.
        public static GameObject Post(Transform parent, Vector3 pos, float h, float r, Material m)
        {
            var mesh = MeshKit.Lathe(new[]
            {
                new Vector2(r * 1.5f, 0f), new Vector2(r * 1.5f, h * 0.05f), new Vector2(r * 1.05f, h * 0.08f), new Vector2(r, h * 0.2f),
                new Vector2(r * 0.9f, h * 0.7f), new Vector2(r * 1.1f, h * 0.9f), new Vector2(r * 1.5f, h * 0.93f), new Vector2(r * 1.5f, h), new Vector2(0.001f, h)
            }, 10, 1f, "Post");
            return Armor.Mk(parent, mesh, m, pos, Vector3.zero, 1f);
        }

        /// A hanging lantern on a timber post: the arm reaches out over the path, braced from below, and a caged
        /// paper lamp hangs from its tip with a warm light inside. Faces +Z; the post stands at `pos`.
        public static GameObject LanternPost(Transform parent, Vector3 pos, float h, float yaw, Material wood, Material metal, Material glow)
        {
            var t = new GameObject("LanternPost").transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            t.localEulerAngles = new Vector3(0f, yaw, 0f);
            Post(t, Vector3.zero, h, 0.075f, wood);
            Armor.Mk(t, MeshKit.RoundedBox(new Vector3(0.08f, 0.08f, 0.66f), 0.02f), wood, new Vector3(0f, h - 0.14f, 0.29f), Vector3.zero, 1f);   // arm
            // The arm used to be a single plain beam. It now leaves a bronze collar on the post and ends in a
            // ferrule, and a turned ring hangs under its outer end: ironwork, not a plank.
            Armor.Mk(t, MeshKit.Torus(0.088f, 0.013f, 16, 5), metal, new Vector3(0f, h - 0.14f, 0.02f));
            Armor.Mk(t, MeshKit.RoundedBox(new Vector3(0.10f, 0.10f, 0.07f), 0.02f), metal, new Vector3(0f, h - 0.14f, 0.60f), Vector3.zero, 1f);
            Armor.Mk(t, MeshKit.Torus(0.030f, 0.008f, 12, 4), metal, new Vector3(0f, h - 0.21f, 0.56f), new Vector3(90f, 0f, 0f));
            Armor.Mk(t, MeshKit.RoundedBox(new Vector3(0.06f, 0.5f, 0.06f), 0.02f), wood, new Vector3(0f, h - 0.38f, 0.18f), new Vector3(-38f, 0f, 0f), 1f); // brace
            var lc = new Vector3(0f, h - 0.66f, 0.58f);
            Armor.Mk(t, MeshKit.RoundedBox(new Vector3(0.30f, 0.04f, 0.30f), 0.015f), metal, lc + Vector3.down * 0.20f, Vector3.zero, 1f);  // base plate
            Art.Cube(t, lc, new Vector3(0.24f, 0.34f, 0.24f), glow);                                                                                 // lit paper body
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    Armor.Mk(t, MeshKit.RoundedBox(new Vector3(0.035f, 0.36f, 0.035f), 0.01f), metal, lc + new Vector3(sx * 0.135f, 0f, sz * 0.135f), Vector3.zero, 1f);
            Art.Cyl(t, lc + Vector3.up * 0.20f, new Vector3(0.22f, 0.03f, 0.22f), metal);   // cap courses
            Art.Cyl(t, lc + Vector3.up * 0.25f, new Vector3(0.17f, 0.025f, 0.17f), metal);
            Art.Ball(t, lc + Vector3.up * 0.30f, new Vector3(0.09f, 0.09f, 0.09f), metal);  // finial
            // The flame breathes a little, in its own phase, so a row of posts does not pulse in lockstep.
            var light = Art.PointLight(t, lc, new Color(1f, 0.78f, 0.45f), 9f, 1.1f);
            var breathe = t.gameObject.AddComponent<Ambient>();
            breathe.Glow = light; breathe.GlowBase = 1.1f; breathe.GlowAmp = 0.14f;
            return t.gameObject;
        }
    }
}
