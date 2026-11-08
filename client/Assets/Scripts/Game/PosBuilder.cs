using UnityEngine;

namespace Lemurian
{
    /// The two outposts (levels 10-20): Pos Gapura (Atlantean, harbour post) and Pos Bara (Garudhar, ember post).
    /// A paved plaza with a gate, tents, a trader's stall, lanterns and crates around the portal that leads home.
    public static class PosBuilder
    {
        public static Transform Build(bool ash)
        {
            var root = new GameObject(ash ? "PosBara" : "PosGapura").transform;
            Atmosphere(ash);
            var cobble = Art.Textured("cobblestone_floor_08", ash ? new Color(0.7f, 0.58f, 0.52f) : Color.white);
            var stone = Art.Textured("rock_wall_08", ash ? new Color(0.78f, 0.62f, 0.58f) : new Color(1f, 0.96f, 0.88f));
            var trim = Art.Mat(ash ? new Color(0.72f, 0.36f, 0.2f) : Art.Gold, 0.4f, 0.5f);
            var rune = Art.Mat(ash ? new Color(1f, 0.5f, 0.15f) : new Color(0.3f, 0.9f, 1f), 1.5f, 0.8f);
            var cloth = Art.Mat(ash ? new Color(0.5f, 0.17f, 0.12f) : new Color(0.15f, 0.3f, 0.5f), 0f, 0.3f);
            var cloth2 = Art.Mat(ash ? new Color(0.2f, 0.18f, 0.18f) : new Color(0.72f, 0.66f, 0.5f), 0f, 0.3f);
            // plaza
            Art.Cyl(root, new Vector3(0, Ground.Y(0, -2) + 0.05f, -2), new Vector3(22f, 0.06f, 20f), cobble);
            // The gate of the post: two candi halves on a paved apron. A candi bentar is split by design, so the
            // rune strip down each inner face is what reads as one gateway when you walk between them.
            var gateRune = Art.Mat(ash ? new Color(1f, 0.5f, 0.15f) : new Color(0.3f, 0.9f, 1f), 2.2f, 0.8f);
            for (int s = -1; s <= 1; s += 2)
            {
                float gx = s * 6.5f, gy = Ground.Y(gx, 6f);
                Ruins.Candi(root, new Vector3(gx, gy, 6f), 3.0f, 2.4f, 4, 1.1f, 0.5f, stone, trim, trim);
                Art.Cube(root, new Vector3(gx, gy + 0.055f, 6f), new Vector3(3.9f, 0.11f, 3.3f), stone);
                for (int k = 0; k < 4; k++)
                {
                    var glyph = Art.Cube(root, new Vector3(gx - s * 1.52f, gy + 0.62f + k * 0.4f, 6f), new Vector3(0.05f, 0.17f, 0.17f), gateRune);
                    glyph.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                }
            }
            // Stone edge blocks close the plaza, with a gap left along the gate path.
            for (int i = 0; i < 24; i++)
            {
                float a = i / 24f * Mathf.PI * 2f, x = Mathf.Cos(a) * 10.4f, z = -2f + Mathf.Sin(a) * 9.4f;
                if (Mathf.Abs(x) < 3.6f) continue;
                bool clear = true;
                for (int l = 0; l < 6 && clear; l++)
                {
                    float la = l / 6f * Mathf.PI * 2f;
                    clear = new Vector2(Mathf.Cos(la) * 11f - x, Mathf.Sin(la) * 10f - z).sqrMagnitude > 3.2f;
                }
                if (!clear) continue;
                var blk = Art.Cube(root, new Vector3(x, Ground.Y(x, z) + 0.18f, z), new Vector3(1.5f, 0.36f, 0.6f), stone);
                blk.transform.localRotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, (i % 3 - 1) * 2.5f);
            }
            // tents around the plaza
            float[][] tents = { new[] { -14f, -2f, 90f }, new[] { 14f, -4f, -90f }, new[] { -12f, 12f, 150f }, new[] { 16f, 10f, -150f } };
            for (int i = 0; i < tents.Length; i++)
                Ruins.Tent(root, new Vector3(tents[i][0], Ground.Y(tents[i][0], tents[i][1]), tents[i][1]), 2.4f, 2.8f, i % 2 == 0 ? cloth : cloth2, trim, Art.Mat(Art.Wood), tents[i][2]);
            // the trader's stall at the NPC position (6, 2): posts, a flared roof and a counter with crates
            var stall = new GameObject("Stall").transform; stall.SetParent(root, false); stall.position = new Vector3(8.5f, Ground.Y(8.5f, 2.5f), 2.5f);
            for (int dx = -1; dx <= 1; dx += 2) for (int dz = -1; dz <= 1; dz += 2) Ruins.Post(stall, new Vector3(dx * 1.6f, 0, dz * 1.2f), 2.6f, 0.12f, Art.Mat(Art.Wood));
            Ruins.Roof(stall, new Vector3(0, 2.55f, 0), 2.9f, 1.4f, cloth, 8);
            Armor.Mk(stall, MeshKit.RoundedBox(new Vector3(3.0f, 0.9f, 0.9f), 0.06f, 3), Art.Mat(Art.Wood), new Vector3(0, 0.45f, 1.2f));
            for (int i = 0; i < 3; i++) Armor.Mk(stall, MeshKit.RoundedBox(new Vector3(0.6f, 0.5f, 0.6f), 0.05f, 3), Art.Mat(Art.Wood), new Vector3(-2.2f + i * 0.7f, 0.25f, -1.7f), new Vector3(0, i * 20f, 0));
            // The awning is fringed with cloth tabs; the counter carries a jar, a meal sack, a bowl of fruit and a bolt of cloth.
            Armor.Mk(stall, MeshKit.RoundedBox(new Vector3(3.4f, 0.07f, 0.07f), 0.02f), Art.Mat(Art.Wood), new Vector3(0f, 2.30f, 1.16f), Vector3.zero, 1f);
            for (int i = 0; i < 7; i++)
                Armor.Mk(stall, MeshKit.RoundedBox(new Vector3(0.16f, 0.30f, 0.03f), 0.01f), i % 2 == 0 ? cloth : cloth2, new Vector3(-1.2f + i * 0.4f, 2.15f, 1.16f), new Vector3(0f, 0f, 45f), 1f);
            var clay = Art.Mat(new Color(0.55f, 0.32f, 0.20f), 0f, 0.25f);
            Art.Cyl(stall, new Vector3(-1.02f, 1.02f, 1.18f), new Vector3(0.12f, 0.12f, 0.12f), clay);
            Art.Cyl(stall, new Vector3(-1.02f, 1.16f, 1.18f), new Vector3(0.055f, 0.09f, 0.055f), clay);
            Armor.Mk(stall, MeshKit.RoundedBox(new Vector3(0.34f, 0.24f, 0.28f), 0.09f), Art.Mat(new Color(0.62f, 0.55f, 0.38f), 0f, 0.2f), new Vector3(0.82f, 1.02f, 1.2f), new Vector3(0f, 12f, 0f), 1f);
            Art.Cyl(stall, new Vector3(0.16f, 0.93f, 1.26f), new Vector3(0.19f, 0.035f, 0.19f), Art.Mat(Art.Wood));
            for (int i = 0; i < 5; i++)
            {
                float a = i * 72f * Mathf.Deg2Rad;
                Art.Ball(stall, new Vector3(0.16f + Mathf.Cos(a) * 0.085f, 1.0f, 1.26f + Mathf.Sin(a) * 0.075f), Vector3.one * 0.048f,
                    Art.Mat(i % 2 == 0 ? new Color(1f, 0.6f, 0.15f) : new Color(0.7f, 0.15f, 0.12f), 0f, 0.25f));
            }
            var bolt = Art.Cyl(stall, new Vector3(-0.44f, 0.96f, 1.22f), new Vector3(0.09f, 0.34f, 0.09f), cloth);
            bolt.transform.localEulerAngles = new Vector3(0f, 0f, 90f);
            // lanterns on posts, arms turned in over the plaza
            var lampGlow = Art.Mat(new Color(1f, 0.8f, 0.4f), 2f);
            for (int i = 0; i < 6; i++)
            {
                float a = i / 6f * Mathf.PI * 2f; float x = Mathf.Cos(a) * 11f, z = -2f + Mathf.Sin(a) * 10f;
                float yaw = Mathf.Atan2(-Mathf.Cos(a), -Mathf.Sin(a)) * Mathf.Rad2Deg;
                Ruins.LanternPost(root, new Vector3(x, Ground.Y(x, z), z), 2.4f, yaw, Art.Mat(Art.Wood), Art.Mat(Art.Bronze), lampGlow);
            }
            // Banners hang from a crossbar lashed to each pole, with a gilt head and two swallowtails that move the
            // eye off a rigid rectangle.
            for (int s = -1; s <= 1; s += 2)
            {
                float px = s * 3.2f, py = Ground.Y(px, 3f), pz = 3f;
                Art.Cyl(root, new Vector3(px, py + 3f, pz), new Vector3(0.08f, 3f, 0.08f), Art.Mat(Art.Wood));
                Art.Ball(root, new Vector3(px, py + 6.08f, pz), Vector3.one * 0.13f, trim);
                Art.Cyl(root, new Vector3(px, py + 5.42f, pz), new Vector3(0.035f, 0.68f, 0.035f), Art.Mat(Art.Wood), new Vector3(0f, 0f, 90f));
                float cx = px + s * 0.62f;
                Armor.Mk(root, MeshKit.RoundedBox(new Vector3(1.02f, 1.75f, 0.03f), 0.012f), cloth, new Vector3(cx, py + 4.5f, pz), new Vector3(0f, s * 7f, 0f), 1f);
                Armor.Mk(root, MeshKit.RoundedBox(new Vector3(1.06f, 0.11f, 0.05f), 0.02f), trim, new Vector3(cx, py + 5.36f, pz), new Vector3(0f, s * 7f, 0f), 1f);
                Armor.Mk(root, MeshKit.RoundedBox(new Vector3(0.42f, 0.46f, 0.028f), 0.01f), cloth, new Vector3(cx - 0.30f, py + 3.44f, pz), new Vector3(0f, s * 7f, 0f), 1f);
                Armor.Mk(root, MeshKit.RoundedBox(new Vector3(0.42f, 0.46f, 0.028f), 0.01f), cloth, new Vector3(cx + 0.30f, py + 3.44f, pz), new Vector3(0f, s * 7f, 0f), 1f);
            }
            // A brazier burns off the plaza's centre, its embers the only warm light at Gapura after dark.
            {
                float bx = -3.4f, bz = -5.2f, by = Ground.Y(bx, bz);
                Art.Cube(root, new Vector3(bx, by + 0.04f, bz), new Vector3(1.5f, 0.08f, 1.5f), Art.Mat(new Color(0.16f, 0.14f, 0.13f)));
                for (int i = 0; i < 8; i++)
                {
                    float a = i / 8f * Mathf.PI * 2f;
                    Art.Ball(root, new Vector3(bx + Mathf.Cos(a) * 0.62f, by + 0.2f, bz + Mathf.Sin(a) * 0.62f), new Vector3(0.34f, 0.30f, 0.34f), stone);
                }
                Art.Cyl(root, new Vector3(bx, by + 0.12f, bz), new Vector3(0.34f, 0.06f, 0.34f), Art.Mat(new Color(0.1f, 0.08f, 0.07f)));
                for (int i = 0; i < 3; i++)
                {
                    var log = Art.Cyl(root, new Vector3(bx + (i - 1) * 0.16f, by + 0.24f, bz), new Vector3(0.09f, 0.36f, 0.09f), Art.Mat(Art.Wood));
                    log.transform.localRotation = Quaternion.Euler(0f, i * 60f, 76f);
                }
                var ember = Art.Mat(new Color(1f, 0.45f, 0.12f), 2.6f, 0f);
                for (int i = 0; i < 7; i++)
                {
                    float a = i * 2.4f;
                    Art.Ball(root, new Vector3(bx + Mathf.Cos(a) * 0.14f, by + 0.30f, bz + Mathf.Sin(a) * 0.14f), Vector3.one * 0.05f, ember);
                }
                Art.PointLight(root, new Vector3(bx, by + 0.85f, bz), new Color(1f, 0.58f, 0.24f), 11f, 3.2f);
            }
            // A weapon rack inside the gate: two posts, a crossbar, and spears resting in it.
            {
                float rx = -3.6f, rz = 3.2f, ry = Ground.Y(rx, rz);
                Art.Cube(root, new Vector3(rx, ry + 0.10f, rz), new Vector3(2.2f, 0.2f, 0.5f), Art.Mat(Art.Wood));
                for (int s = -1; s <= 1; s += 2) Art.Cyl(root, new Vector3(rx + s * 1.0f, ry + 0.9f, rz), new Vector3(0.07f, 0.9f, 0.07f), Art.Mat(Art.Wood));
                Art.Cyl(root, new Vector3(rx, ry + 1.55f, rz), new Vector3(0.06f, 1.06f, 0.06f), Art.Mat(Art.Wood), new Vector3(0f, 0f, 90f));
                for (int i = 0; i < 3; i++)
                {
                    float sx = rx - 0.52f + i * 0.52f;
                    var shaft = Art.Cyl(root, new Vector3(sx, ry + 0.9f, rz + 0.05f), new Vector3(0.035f, 1.05f, 0.035f), Art.Mat(Art.Wood));
                    shaft.transform.localRotation = Quaternion.Euler(0f, 0f, 8f + i * 2f);
                    Art.Cube(root, new Vector3(sx + 0.16f, ry + 1.86f, rz + 0.05f), new Vector3(0.06f, 0.24f, 0.02f), Art.Mat(Art.Crystal));
                }
            }
            // Crates, sacks and a bench settle the ground the tents stand on.
            var rng = new System.Random(ash ? 5 : 8);
            var crateM = Art.Mat(Art.Wood);
            var sackM = Art.Mat(new Color(0.62f, 0.55f, 0.38f), 0f, 0.2f);
            // Stores sit between the tents and the paving, clear of the canvas so they read as goods set down outside.
            float[][] stores = { new[] { -9.9f, -4.4f }, new[] { 10.8f, -4.8f }, new[] { -9.4f, 9.6f }, new[] { 12.6f, 8.4f } };
            for (int i = 0; i < stores.Length; i++)
            {
                float sx = stores[i][0], sz = stores[i][1], sy = Ground.Y(sx, sz);
                for (int c = 0; c < 3; c++)
                    Armor.Mk(root, MeshKit.RoundedBox(new Vector3(0.62f, 0.52f, 0.62f), 0.05f, 3), crateM,
                        new Vector3(sx + (c % 2) * 0.66f, sy + 0.26f + (c == 2 ? 0.52f : 0f), sz + (c / 2) * 0.66f), new Vector3(0f, (i * 23 + c * 11) % 30, 0f), 1f);
                for (int s = 0; s < 2; s++)
                    Armor.Mk(root, MeshKit.RoundedBox(new Vector3(0.38f, 0.28f, 0.30f), 0.11f, 2), sackM,
                        new Vector3(sx - 0.5f + s * 0.46f, sy + 0.14f, sz - 0.6f), new Vector3(0f, i * 17 + s * 40, 0f), 1f);
            }
            {
                float bx2 = 11.2f, bz2 = 2.6f, by2 = Ground.Y(bx2, bz2);
                Armor.Mk(root, MeshKit.RoundedBox(new Vector3(2.0f, 0.09f, 0.5f), 0.02f), Art.Mat(Art.Wood), new Vector3(bx2, by2 + 0.45f, bz2), Vector3.zero, 1f);
                for (int s = -1; s <= 1; s += 2) Art.Cube(root, new Vector3(bx2 + s * 0.8f, by2 + 0.22f, bz2), new Vector3(0.16f, 0.44f, 0.42f), stone);
            }
            // trees at the edge
            for (int i = 0; i < 28; i++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f, r = 32f + (float)rng.NextDouble() * 50f;
                float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
                if (Mathf.Abs(x) > 90f || Mathf.Abs(z) > 90f) continue;
                Flora.Palm(root, new Vector3(x, Ground.Y(x, z), z), 6f + (float)rng.NextDouble() * 3f, (float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 0.5f);
            }
            return root;
        }

        static void Atmosphere(bool ash)
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = ash ? new Color(1f, 0.74f, 0.52f) : new Color(1f, 0.92f, 0.78f);
            sun.intensity = ash ? 1.1f : 1.25f;
            sun.transform.rotation = Quaternion.Euler(ash ? 38f : 48f, ash ? 40f : -35f, 0f);
            sun.shadows = LightShadows.Soft;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = ash ? new Color(0.74f, 0.60f, 0.58f) : new Color(0.48f, 0.52f, 0.58f);
            if (!ash) DayNight.Attach(sun);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = ash ? 0.0012f : 0.0007f;
            RenderSettings.fogColor = ash ? new Color(0.55f, 0.40f, 0.34f) : new Color(0.62f, 0.78f, 0.80f);
            // The ash zone has no DayNight to drive the height fog, so it holds one fixed dust palette.
            if (ash) HeightFog.Tick(RenderSettings.fogColor, 1f, -sun.transform.forward, true);
        }
    }
}
