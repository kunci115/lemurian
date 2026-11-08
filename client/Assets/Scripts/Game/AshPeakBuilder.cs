using UnityEngine;

namespace Lemurian
{
    /// Ash Peak Reach, the Garudhar starter zone: basalt terraces under a smoking volcano, geothermal forges,
    /// meru-roofed halls with red bark-cloth banners, and a crater rim. Coordinates match the server (x, y) -> (x, z).
    public static class AshPeakBuilder
    {
        static readonly Vector2[] Avoid =
        {
            new Vector2(0, 0), new Vector2(-50, 50), new Vector2(55, 40), new Vector2(68, -58), new Vector2(-60, -66),
        };
        static readonly float[] AvoidR = { 14, 20, 17, 20, 28 };

        static readonly Color Basalt = new Color(0.27f, 0.26f, 0.28f);
        static Material BasaltMat() { return Art.Textured("rock_wall_08", new Color(0.78f, 0.72f, 0.70f)); }
        static readonly Color Ash = new Color(0.34f, 0.31f, 0.30f);
        static readonly Color Ember = new Color(1f, 0.46f, 0.12f);
        static readonly Color BarkRed = new Color(0.62f, 0.14f, 0.10f);

        public static Transform Build()
        {
            var root = new GameObject("AshPeakReach").transform;
            Atmosphere();
            Terrain(root);
            Volcano(root);
            OathStone(root);
            Aerie(root);
            ColdForge(root);
            RefugeeStrand(root);
            CraterRim(root);
            Vegetation(root);
            Embers(root);
            return root;
        }

        static void Atmosphere()
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.70f, 0.48f);
            sun.intensity = 1.6f;
            sun.transform.rotation = Quaternion.Euler(40f, 205f, 0f);
            sun.shadows = LightShadows.Soft;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.74f, 0.60f, 0.58f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = 0.0012f;
            RenderSettings.fogColor = new Color(0.55f, 0.40f, 0.34f);
            HeightFog.Tick(RenderSettings.fogColor, 1f, -sun.transform.forward, true);
        }

        static void Terrain(Transform root)
        {
            Art.Cube(root, new Vector3(0, -1.5f, 0), new Vector3(1600, 1, 1600), Art.Mat(new Color(0.10f, 0.20f, 0.26f), 0.15f, 0.9f)); // sea beyond the black cliffs
            // Darker cinder patches and lava veins across the slopes.
            var rng = new System.Random(21);
            for (int i = 0; i < 40; i++)
            {
                float x = (float)(rng.NextDouble() * 190 - 95), z = (float)(rng.NextDouble() * 190 - 95);
                float r = 3f + (float)rng.NextDouble() * 7f;
                Art.Cyl(root, new Vector3(x, 0.02f, z), new Vector3(r, 0.01f, r), Art.Mat(new Color(0.12f, 0.11f, 0.12f)));
            }
            for (int i = 0; i < 16; i++)
            {
                float x = (float)(rng.NextDouble() * 180 - 90), z = (float)(rng.NextDouble() * 180 - 90);
                if (!Clear(x, z)) continue;
                Art.Cube(root, new Vector3(x, 0.03f, z), new Vector3(0.5f, 0.02f, 6f + (float)rng.NextDouble() * 8f), Art.Mat(Ember, 1.4f), new Vector3(0, (float)rng.NextDouble() * 180, 0));
            }
            // Basalt terraces stepping up toward the Aerie.
            for (int t = 0; t < 4; t++)
                Art.Cube(root, new Vector3(-50f - t * 1.0f, 0.4f + t * 0.8f, 56f + t * 2.0f), new Vector3(34 - t * 6, 0.8f, 26 - t * 4), BasaltMat());
            // Paths of beaten ash.
            // Roads are painted into the terrain.
        }

        static void Path(Transform root, Vector2 a, Vector2 b)
        {
            var d = b - a;
            Art.Cube(root, new Vector3((a.x + b.x) / 2, 0.02f, (a.y + b.y) / 2), new Vector3(d.magnitude, 0.06f, 3.2f), Art.Mat(new Color(0.46f, 0.38f, 0.33f)), new Vector3(0, -Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, 0));
        }

        static bool Clear(float x, float z)
        {
            for (int i = 0; i < Avoid.Length; i++) if ((new Vector2(x, z) - Avoid[i]).magnitude < AvoidR[i]) return false;
            return true;
        }

        static void Volcano(Transform root)
        {
            // The mountain is the Terrain; here only the molten crown and the smoke column above the highest ridge.
            float px = 10f, pz = 148f;
            float top = Ground.Y(px, pz);
            var v = new GameObject("VolcanoCrown").transform;
            v.SetParent(root, false);
            v.localPosition = new Vector3(px, top, pz);
            var glow = Art.Mat(Ember, 1.8f);
            var crater = Art.Ball(v, new Vector3(0, 0.5f, 0), new Vector3(30, 5, 22), Art.Mat(Ember, 2.4f));
            crater.AddComponent<Ambient>().Glow = Art.PointLight(crater.transform, new Vector3(0, 2, 0), new Color(1f, 0.5f, 0.2f), 260f, 3f);
            for (int i = 0; i < 7; i++)
                Art.Ball(v, new Vector3(Mathf.Sin(i) * 5, 14 + i * 15, 0), new Vector3(24 + i * 6, 13, 24 + i * 6), Art.Ghost(new Color(0.28f, 0.25f, 0.25f, 0.5f)));
            for (int i = 0; i < 5; i++)
            {
                float vx = px - 30 + i * 15, vzz = pz - 26 - i * 3;
                var vein = Art.Cube(root, new Vector3(vx, Ground.Y(vx, vzz) + 1f, vzz), new Vector3(1.6f, 0.4f, 28f), glow, new Vector3(-35, 0, (i - 2) * 6));
                vein.AddComponent<Ambient>().PulseAmp = 0.08f;
            }
        }

        static void OathStone(Transform root)
        {
            var g = new GameObject("BatuSumpah").transform;
            g.SetParent(root, false);
            var basalt = BasaltMat();
            Art.Cyl(g, new Vector3(0, 0.15f, 0), new Vector3(15f, 0.15f, 15f), Art.Mat(new Color(0.28f, 0.26f, 0.27f)));
            for (int i = 0; i < 12; i++)
            {
                float a = i * 30f * Mathf.Deg2Rad;
                Art.Cube(g, new Vector3(Mathf.Cos(a) * 6.6f, 0.7f, Mathf.Sin(a) * 6.6f), new Vector3(0.7f, 1.4f, 0.7f), basalt, new Vector3(0, -i * 30f, 0));
            }
            // The monolith: tall, slightly leaning, runes glowing ember-orange.
            var stone = Art.Cube(g, new Vector3(0, 4.5f, 0), new Vector3(2.0f, 9f, 1.3f), basalt, new Vector3(0, 12, 3));
            for (int i = 0; i < 6; i++)
                Art.Cube(stone.transform, new Vector3(0, -0.4f + i * 0.14f, 0.52f), new Vector3(0.5f - (i % 2) * 0.2f, 0.035f, 0.02f), Art.Mat(Ember, 2.0f));
            var l = Art.PointLight(stone.transform, new Vector3(0, 0, 2f), Ember, 18f, 1.5f);
            stone.AddComponent<Ambient>().Glow = l;
            // Braziers.
            for (int s = -1; s <= 1; s += 2)
            {
                var bronze = Art.Mat(Art.Bronze);
                Art.Cyl(g, new Vector3(s * 4.5f, 0.7f, 3f), new Vector3(0.16f, 0.7f, 0.16f), bronze);   // slim post
                Armor.Mk(g, MeshKit.Lathe(new[]
                {
                    new Vector2(0.14f, 0f), new Vector2(0.50f, 0.10f), new Vector2(0.62f, 0.30f), new Vector2(0.60f, 0.36f),
                }, 14, 1f, "BrazierBowl"), bronze, new Vector3(s * 4.5f, 1.38f, 3f));
                Art.Cyl(g, new Vector3(s * 4.5f, 1.72f, 3f), new Vector3(0.95f, 0.025f, 0.95f), Art.Mat(new Color(0.55f, 0.12f, 0.05f), 1.1f));   // banked coals
                var fire = Fire.Build(g, new Vector3(s * 4.5f, 1.74f, 3f), 0.75f, Art.Mat(Ember, 1.3f));
                var a = fire.AddComponent<Ambient>(); a.PulseAmp = 0.2f;
                a.Glow = Art.PointLight(fire.transform, Vector3.zero, new Color(1f, 0.55f, 0.2f), 14f, 1.3f);
            }
        }

        static void Aerie(Transform root)
        {
            var g = new GameObject("PuncakWirakan").transform;
            g.SetParent(root, false);
            g.localPosition = new Vector3(-50, 3.2f, 50);
            var wood = Art.Mat(new Color(0.30f, 0.17f, 0.12f));
            var red = Art.Mat(BarkRed);
            var gold = Art.Mat(Art.Gold, 0.4f, 0.5f);
            var stone = BasaltMat();
            var trim = Art.Mat(new Color(0.38f, 0.23f, 0.17f));
            var recess = Art.Mat(new Color(0.15f, 0.13f, 0.12f));
            // Long hall on a stepped terrace: two stone courses and a timber border, so the floor sits on carved
            // stone rather than a plain slab.
            Art.Cube(g, new Vector3(0, 0.09f, 0), new Vector3(20.6f, 0.18f, 12.6f), stone);
            Art.Cube(g, new Vector3(0, 0.22f, 0), new Vector3(19.4f, 0.14f, 11.4f), stone);
            Art.Cube(g, new Vector3(0, 0.31f, 0), new Vector3(18.0f, 0.10f, 10.0f), trim);
            // Turned posts on stone feet, a beam tying each row of tops.
            for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z += 2)
                {
                    var p = new Vector3(x * 7f, 0.36f, z * 4f);
                    Art.Cube(g, p, new Vector3(0.78f, 0.24f, 0.78f), stone);
                    Ruins.Post(g, p + Vector3.up * 0.12f, 3.32f, 0.27f, wood);
                }
            for (int z = -1; z <= 1; z += 2)
                Art.Cube(g, new Vector3(0, 3.62f, z * 4f), new Vector3(14.4f, 0.24f, 0.28f), wood);
            for (int x = -1; x <= 1; x += 2)
                Art.Cube(g, new Vector3(x * 7f, 3.62f, 0), new Vector3(0.28f, 0.24f, 8.4f), wood);
            // Low carved parapets on the quiet sides: a panel between each pair of posts, with its own relief.
            // The front stays open for the gate and the west side for the bridge.
            for (int s = -1; s <= 1; s += 2)
                Parapet(g, new Vector3(s * 3.5f, 0.79f, -4f), 6.0f, 180f, stone, trim, gold, recess);
            Parapet(g, new Vector3(7f, 0.79f, 0f), 6.9f, 90f, stone, trim, gold, recess);
            // Gate on the terrace lip, carved stone at the head of the approach.
            Ruins.Gateway(g, new Vector3(0, 0.18f, 6.0f), 3.4f, 3.0f, stone, trim);
            // Three tiers of roof with hip ridges and upswept tips, like a Balinese meru.
            Ruins.TieredRoof(g, new Vector3(0, 3.8f, 0), 20, 12, 3, 2.2f, 1.8f, red, gold);
            Art.Ball(g, new Vector3(0, 9.6f, 0), new Vector3(0.7f, 0.7f, 0.7f), gold);
            // Wing-crest banners on poles.
            for (int s = -1; s <= 1; s += 2)
            {
                Art.Cyl(g, new Vector3(s * 10f, 3.5f, 6f), new Vector3(0.12f, 3.5f, 0.12f), wood);
                var banner = Art.Cube(g, new Vector3(s * 10f + s * 0.9f, 5.5f, 6f), new Vector3(1.6f, 2.4f, 0.05f), red);
                banner.AddComponent<Ambient>().BobAmp = 0.06f;
                Art.Cube(g, new Vector3(s * 10f + s * 0.9f, 6.0f, 6.04f), new Vector3(0.9f, 0.3f, 0.03f), gold);
            }
            // Rope bridge across the gap to the lower terrace.
            for (int i = 0; i < 12; i++)
                Art.Cube(g, new Vector3(-12f - i * 1.5f, -0.5f - i * 0.04f, -3f), new Vector3(1.3f, 0.1f, 2.2f), wood);
            // Hearth ring: a stone disc and a curb of upright stones under the hall's central fire.
            Art.Cyl(g, new Vector3(0, 0.39f, 0), new Vector3(2.9f, 0.06f, 2.9f), stone);
            for (int i = 0; i < 10; i++)
            {
                float a = i / 10f * Mathf.PI * 2f;
                Art.Cube(g, new Vector3(Mathf.Cos(a) * 1.5f, 0.5f, Mathf.Sin(a) * 1.5f), new Vector3(0.22f, 0.3f, 0.34f), stone, new Vector3(0, -a * Mathf.Rad2Deg, 0));
            }
            var fire = Fire.Build(g, new Vector3(0, 0.6f, 0), 0.75f, Art.Mat(Ember, 1.3f));
            fire.AddComponent<Ambient>().Glow = Art.PointLight(fire.transform, Vector3.zero, new Color(1f, 0.6f, 0.3f), 18f, 1.6f);
        }

        /// A low carved wall panel between two posts: stone body, timber cap rail, and a relief on the outer face.
        static void Parapet(Transform parent, Vector3 pos, float w, float yaw, Material stone, Material trim, Material accent, Material recess)
        {
            var t = new GameObject("Parapet").transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            t.localEulerAngles = new Vector3(0f, yaw, 0f);
            Armor.Mk(t, MeshKit.RoundedBox(new Vector3(w, 0.86f, 0.26f), 0.04f), stone, Vector3.zero, Vector3.zero, 1f);
            Armor.Mk(t, MeshKit.RoundedBox(new Vector3(w + 0.10f, 0.12f, 0.34f), 0.03f), trim, new Vector3(0, 0.49f, 0), Vector3.zero, 1f);
            // The carved field is gilded: a gold frame and medallion on the dark recess, so it reads from the hall floor.
            Ruins.Relief(t, new Vector3(0, 0.02f, 0.14f), Vector3.forward, Mathf.Min(w * 0.55f, 2.6f), 0.62f, accent, recess);
        }

        static void ColdForge(Transform root)
        {
            var g = new GameObject("TungkuBeku").transform;
            g.SetParent(root, false);
            g.localPosition = new Vector3(55, 0, 40);
            var stone = BasaltMat();
            var trim = Art.Mat(new Color(0.40f, 0.20f, 0.15f));
            var recess = Art.Mat(new Color(0.15f, 0.13f, 0.12f));
            var iron = Art.Mat(new Color(0.14f, 0.14f, 0.16f), 0.1f, 0.7f);
            // Forge house: thick walls on a moulded plinth, a carved front and a squat stepped chimney, cold and silent.
            Art.Cube(g, new Vector3(-4, 0.14f, -2), new Vector3(11f, 0.28f, 9f), trim);
            Art.Cube(g, new Vector3(-4, 1.9f, -2), new Vector3(10, 3.5f, 8), stone);
            Art.Cube(g, new Vector3(-4, 3.85f, -2), new Vector3(11, 0.4f, 9), trim);
            Ruins.TieredRoof(g, new Vector3(-4, 4.1f, -2), 12, 10, 1, 3.0f, 0f, Art.Mat(new Color(0.40f, 0.14f, 0.12f)), Art.Mat(new Color(0.30f, 0.28f, 0.30f)));
            // Door, and a carved panel either side of it; the side wall carries one more.
            Ruins.Doorway(g, new Vector3(-4, 0.15f, 0), 1.9f, 2.6f, 2f, stone, trim, recess);
            for (int s = -1; s <= 1; s += 2)
                Ruins.Relief(g, new Vector3(-4 + s * 3.3f, 1.95f, 2.02f), Vector3.forward, 1.7f, 1.55f, stone, recess);
            Ruins.Relief(g, new Vector3(1.02f, 1.95f, -2f), Vector3.right, 1.9f, 1.55f, stone, recess);
            // Chimney: moulded bands and a stepped cap.
            Art.Cube(g, new Vector3(-6.5f, 6.5f, -3), new Vector3(1.8f, 5f, 1.8f), stone);
            for (int i = 0; i < 2; i++)
                Art.Cube(g, new Vector3(-6.5f, 5.1f + i * 2.6f, -3), new Vector3(2.06f, 0.22f, 2.06f), trim);
            Art.Cube(g, new Vector3(-6.5f, 9.2f, -3), new Vector3(2.4f, 0.5f, 2.4f), stone);
            Art.Cube(g, new Vector3(-6.5f, 9.55f, -3), new Vector3(2.85f, 0.2f, 2.85f), trim);
            // Anvil on a stone plinth, tongs and hammers hung by the door, bars stacked against the wall.
            Art.Cube(g, new Vector3(2.5f, 0.16f, -1), new Vector3(1.2f, 0.32f, 0.9f), stone);
            Art.Cube(g, new Vector3(2.5f, 0.7f, -1), new Vector3(1.4f, 0.8f, 0.7f), Art.Mat(Art.DarkStone, 0f, 0.5f));
            Art.Cube(g, new Vector3(2.5f, 1.15f, -1), new Vector3(2.0f, 0.2f, 0.7f), Art.Mat(Art.DarkStone, 0f, 0.5f));
            for (int i = 0; i < 3; i++)
            {
                float x = -6.3f + i * 0.55f;
                Art.Cyl(g, new Vector3(x, 2.35f, 2.18f), new Vector3(0.05f, 0.42f, 0.05f), iron, new Vector3(10, 0, 0));
                Art.Cube(g, new Vector3(x, 2.78f, 2.22f), new Vector3(0.2f, 0.12f, 0.09f), iron, new Vector3(0, 0, i == 1 ? 90 : 0));
            }
            for (int i = 0; i < 5; i++)
                Art.Cyl(g, new Vector3(1.32f, 0.72f, -4.4f + i * 0.22f), new Vector3(0.08f, 0.62f, 0.08f), iron, new Vector3(0, 0, 7 + i * 2));
            // Quench trough on a timber frame, banded with iron.
            Art.Cube(g, new Vector3(4.5f, 0.45f, -3), new Vector3(3f, 0.6f, 1.2f), Art.Mat(new Color(0.10f, 0.25f, 0.30f), 0.15f, 0.6f));
            for (int i = 0; i < 2; i++)
                Art.Cube(g, new Vector3(3.4f + i * 2.2f, 0.45f, -3), new Vector3(0.12f, 0.66f, 1.3f), iron);
            // The Cold Hearth (node at 54, 42): a stone bowl with a banked ember.
            var hearth = new GameObject("ColdHearth").transform;
            hearth.SetParent(root, false);
            hearth.localPosition = new Vector3(54, 0, 42);
            Art.Cyl(hearth, new Vector3(0, 0.45f, 0), new Vector3(2.2f, 0.45f, 2.2f), stone);
            Art.Cyl(hearth, new Vector3(0, 0.92f, 0), new Vector3(1.7f, 0.04f, 1.7f), Art.Mat(new Color(0.9f, 0.3f, 0.1f), 1.0f));
            var ember = Fire.Build(hearth, new Vector3(0, 0.94f, 0), 0.55f, Art.Mat(Ember, 1.6f));
            var a = ember.AddComponent<Ambient>(); a.PulseAmp = 0.18f;
            a.Glow = Art.PointLight(ember.transform, new Vector3(0, 0.6f, 0), new Color(1f, 0.5f, 0.2f), 14f, 1.2f); a.GlowBase = 1.2f; a.GlowAmp = 0.4f;
        }

        static void RefugeeStrand(Transform root)
        {
            var g = new GameObject("PantaiPengungsi").transform;
            g.SetParent(root, false);
            g.localPosition = new Vector3(68, 0, -58);
            Art.Cube(g, new Vector3(6, 0.06f, 0), new Vector3(34, 0.12f, 40), Art.Mat(Art.Sand));
            var hull = Art.Mat(new Color(0.34f, 0.24f, 0.15f));
            var gilt = Art.Mat(Art.Gold, 0.4f, 0.5f);
            // Three wrecked Atlantean ships: tilted hulls, snapped masts, gilt still on the prows.
            for (int i = 0; i < 3; i++)
            {
                var ship = new GameObject("Wreck").transform;
                ship.SetParent(g, false);
                ship.localPosition = new Vector3(8 + i * 3f, 0.3f, -10 + i * 9f);
                ship.localEulerAngles = new Vector3(0, 20 + i * 55, 12 - i * 9);
                Art.Cube(ship, new Vector3(0, 0.8f, 0), new Vector3(3f, 1.8f, 9f), hull);
                Art.Cube(ship, new Vector3(0, 1.1f, 4.6f), new Vector3(2f, 1.4f, 1.8f), hull, new Vector3(-20, 0, 0));
                Art.Cube(ship, new Vector3(0, 1.3f, 5.6f), new Vector3(0.3f, 0.3f, 0.8f), gilt);
                Art.Cyl(ship, new Vector3(0, 3.5f, -1f), new Vector3(0.18f, 2.2f, 0.18f), Art.Mat(Art.Wood), new Vector3(15, 0, 28));
            }
            // Graves: low mounds with a stick and a strip of cloth.
            var rng = new System.Random(5);
            for (int i = 0; i < 14; i++)
            {
                float x = -6f + (float)rng.NextDouble() * 12f, z = -12f + (float)rng.NextDouble() * 24f;
                Art.Ball(g, new Vector3(x, 0.08f, z), new Vector3(1.6f, 0.35f, 0.8f), Art.Mat(new Color(0.40f, 0.36f, 0.32f)));
                Art.Cyl(g, new Vector3(x, 0.7f, z - 0.4f), new Vector3(0.05f, 0.6f, 0.05f), Art.Mat(Art.Wood));
                Art.Cube(g, new Vector3(x + 0.15f, 1.1f, z - 0.4f), new Vector3(0.3f, 0.18f, 0.02f), Art.Mat(i % 2 == 0 ? BarkRed : Art.Cloth)).AddComponent<Ambient>().BobAmp = 0.03f;
            }
            Art.PointLight(g, new Vector3(0, 6, 0), new Color(0.9f, 0.7f, 0.6f), 30f, 0.5f);
        }

        static void CraterRim(Transform root)
        {
            var g = new GameObject("BibirKawah").transform;
            g.SetParent(root, false);
            g.localPosition = new Vector3(-60, 0, -66);
            var rock = Art.Textured("gray_rocks", new Color(0.45f, 0.4f, 0.4f));
            // Ring of jagged rim rocks.
            var rng = new System.Random(8);
            for (int i = 0; i < 26; i++)
            {
                float a = i * (360f / 26f) * Mathf.Deg2Rad, r = 25f + (float)rng.NextDouble() * 3f;
                float h = 2.5f + (float)rng.NextDouble() * 4.5f;
                Art.Cube(g, new Vector3(Mathf.Cos(a) * r, h * 0.5f, Mathf.Sin(a) * r), new Vector3(2.4f, h, 2.0f + (float)rng.NextDouble()), rock, new Vector3((float)rng.NextDouble() * 12, (float)rng.NextDouble() * 360, (float)rng.NextDouble() * 12));
            }
            // The lava floor: crusted veins that drift and breathe, not a flat glowing disc.
            var lava = Art.Cyl(g, new Vector3(0, 0.05f, -6f), new Vector3(52f, 0.05f, 52f), LavaKit.Make(6f));
            lava.AddComponent<LavaFlow>();
            var la = lava.AddComponent<Ambient>(); la.PulseAmp = 0.012f;
            la.Glow = Art.PointLight(lava.transform, new Vector3(0, 12f, 0), new Color(1f, 0.45f, 0.15f), 60f, 2.2f); la.GlowBase = 2.2f; la.GlowAmp = 0.6f;
            // Embers lift off the melt and drift over the rim, so the crater breathes even without the pulse.
            Ambience.Embers(g, new Vector3(0, 0.6f, -6f), 22f, 55, new Color(1f, 0.55f, 0.16f));
            // The four safe stone platforms (server: (-80,-72), (-40,-72), (-60,-92), (-60,-52), radius 4.5).
            Vector2[] plat = { new Vector2(-80, -72), new Vector2(-40, -72), new Vector2(-60, -92), new Vector2(-60, -52) };
            foreach (var p in plat)
            {
                var pl = new GameObject("Platform").transform;
                pl.SetParent(root, false);
                pl.localPosition = new Vector3(p.x, 0, p.y);
                Art.Cyl(pl, new Vector3(0, 0.45f, 0), new Vector3(9.4f, 0.45f, 9.4f), Art.Mat(new Color(0.34f, 0.32f, 0.34f)));
                Art.Cyl(pl, new Vector3(0, 0.92f, 0), new Vector3(8.2f, 0.03f, 8.2f), Art.Mat(new Color(0.3f, 0.9f, 1f), 1.4f));
                Art.Cyl(pl, new Vector3(0, 0.95f, 0), new Vector3(6.2f, 0.03f, 6.2f), Art.Mat(new Color(0.34f, 0.32f, 0.34f)));
            }
            // Wind-banner poles for the ridge run (server waypoints (20,75), (75,45), (30,5)).
            Vector2[] banners = { new Vector2(20, 75), new Vector2(75, 45), new Vector2(30, 5) };
            foreach (var b in banners)
            {
                var bn = new GameObject("WindBanner").transform;
                bn.SetParent(root, false);
                bn.localPosition = new Vector3(b.x, 0, b.y);
                Art.Cyl(bn, new Vector3(0, 3f, 0), new Vector3(0.12f, 3f, 0.12f), Art.Mat(Art.Wood));
                Art.Cube(bn, new Vector3(1.0f, 5.2f, 0), new Vector3(2.0f, 1.2f, 0.04f), Art.Mat(BarkRed, 0.2f)).AddComponent<Ambient>().BobAmp = 0.1f;
                Art.Ball(bn, new Vector3(0, 6.2f, 0), new Vector3(0.4f, 0.4f, 0.4f), Art.Mat(Art.Gold, 1.0f));
            }
        }

        static void Vegetation(Transform root)
        {
            var g = new GameObject("Vegetation").transform;
            g.SetParent(root, false);
            var rng = new System.Random(77);
            var trunk = Art.Mat(new Color(0.24f, 0.17f, 0.12f));
            var pine = Art.Mat(new Color(0.10f, 0.28f, 0.17f), 0f, 0.2f);
            var pine2 = Art.Mat(new Color(0.14f, 0.34f, 0.20f), 0f, 0.2f);
            var dead = Art.Mat(new Color(0.20f, 0.17f, 0.15f));
            var rock = Art.Mat(new Color(0.22f, 0.21f, 0.22f), 0f, 0.05f);
            var fern = Art.Mat(new Color(0.20f, 0.40f, 0.22f), 0f, 0.3f);
            int placed = 0;
            for (int tries = 0; tries < 900 && placed < 150; tries++)
            {
                float x = (float)(rng.NextDouble() * 192 - 96), z = (float)(rng.NextDouble() * 192 - 96);
                if (!Clear(x, z)) continue;
                placed++;
                double k = rng.NextDouble();
                if (k < 0.4)
                {
                    float h = 5f + (float)rng.NextDouble() * 4f;
                    var t = new GameObject("Pine").transform;
                    t.SetParent(g, false);
                    t.localPosition = new Vector3(x, Ground.Y(x, z), z);
                    Art.Cyl(t, new Vector3(0, h * 0.25f, 0), new Vector3(0.35f, h * 0.25f, 0.35f), trunk);
                    for (int l = 0; l < 4; l++)
                        Art.Pyramid(t, new Vector3(0, h * 0.28f + l * h * 0.17f, 0), 3.4f - l * 0.7f, 3.4f - l * 0.7f, h * 0.3f, l % 2 == 0 ? pine : pine2, l * 20f);
                }
                else if (k < 0.55)
                {
                    float h = 3f + (float)rng.NextDouble() * 3f;
                    var t = Art.Cyl(g, new Vector3(x, Ground.Y(x, z) + h * 0.5f, z), new Vector3(0.22f, h * 0.5f, 0.22f), dead, new Vector3((float)rng.NextDouble() * 10, 0, (float)rng.NextDouble() * 10));
                    for (int b = 0; b < 3; b++) Art.Cyl(t.transform, new Vector3(0, 0.3f + b * 0.2f, 0), new Vector3(0.3f, 0.5f, 0.3f), dead, new Vector3(0, 0, 55 + b * 20));
                }
                else if (k < 0.8)
                {
                    for (int f = 0; f < 5; f++)
                        Flora.Fern(g, new Vector3(x, Ground.Y(x, z), z), f * 36f);
                }
                else
                {
                    float s = 0.8f + (float)rng.NextDouble() * 1.8f;
                    Art.Cube(g, new Vector3(x, Ground.Y(x, z) + s * 0.4f, z), new Vector3(s * 1.6f, s * 0.9f, s * 1.3f), rock, new Vector3((float)rng.NextDouble() * 20, (float)rng.NextDouble() * 360, (float)rng.NextDouble() * 20));
                }
            }
        }

        /// A few dozen embers drifting upward over the whole reach: cheap atmosphere.
        static void Embers(Transform root)
        {
            var g = new GameObject("Embers").transform;
            g.SetParent(root, false);
            var m = Art.Mat(Ember, 2.0f);
            for (int i = 0; i < 70; i++)
            {
                var e = Art.Cube(g, new Vector3(Random.Range(-90f, 90f), Random.Range(0.5f, 14f), Random.Range(-90f, 90f)), Vector3.one * Random.Range(0.06f, 0.14f), m);
                e.AddComponent<RisingEmber>();
            }
        }
    }

    /// Drifts upward with a slight sway and wraps back to the ground.
    public sealed class RisingEmber : MonoBehaviour
    {
        float _speed, _sway, _t0;
        void Start() { _speed = Random.Range(0.6f, 1.6f); _sway = Random.Range(0.3f, 1.2f); _t0 = Random.value * 6f; }
        void Update()
        {
            var p = transform.position;
            p.y += _speed * Time.deltaTime;
            p.x += Mathf.Sin(Time.time * 0.7f + _t0) * _sway * Time.deltaTime;
            if (p.y > 16f) p.y = 0.3f;
            transform.position = p;
        }
    }
}
