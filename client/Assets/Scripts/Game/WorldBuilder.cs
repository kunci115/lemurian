using System.Collections.Generic;
using UnityEngine;

namespace Lemurian
{
    /// Builds Kemuning Reach from primitives. Architecture borrows from the old kingdoms:
    /// candi bentar split gate (Majapahit), stepped candi terraces (Borobudur/Singasari),
    /// meru tiered roofs (Bali), pinisi schooners (Sulawesi). Coordinates match the server: (x, y) -> (x, z).
    public static class WorldBuilder
    {
        static readonly Vector2[] AvoidCentres =
        {
            new Vector2(0, 0), new Vector2(60, 32), new Vector2(-45, 55), new Vector2(70, -55),
            new Vector2(-62, -68), new Vector2(-55, -28), new Vector2(-22, -18),
        };
        static readonly float[] AvoidRadii = { 14, 17, 18, 17, 22, 13, 8 };

        public static Transform Build()
        {
            var root = new GameObject("KemuningReach").transform;
            Atmosphere();
            Terrain(root);
            // Roads are painted into the terrain.
            DrownedGate(root);
            NpcStations(root);
            Banners.Build(root);
            ReactorHall(root);
            GlassOrchard(root);
            WhisperPier(root);
            UnfinishedRing(root);
            DesertersCamp(root);
            SurveyStake(root);
            ArchiveTent(root);
            Roadside(root);
            Vegetation(root);
            Wildlife.Birds(root, new Vector3(0f, 0f, 0f), 34f, 21f, 12, 3);      // gulls over the hub
            Wildlife.Birds(root, new Vector3(0f, 0f, -70f), 26f, 13f, 8, 11);    // and the coast
            return root;
        }

        static void Atmosphere()
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.92f, 0.78f);
            sun.intensity = 1.25f;
            sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            sun.shadows = LightShadows.Soft;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.48f, 0.52f, 0.58f);
            DayNight.Attach(sun);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = 0.0007f;
            RenderSettings.fogColor = new Color(0.62f, 0.78f, 0.80f);
        }

        static void Terrain(Transform root)
        {
            // The ground itself is the Terrain; here only the sea around the island.
            WaterKit.Plane(root, new Vector3(0, -1.0f, 0), 1600f, 18f, new Vector2(1f, 0.35f), 0.02f, WaterKit.Surface(18f));
            WaterKit.Surf(root, -1.0f); // foam along the whole coast, where the seabed crosses the waterline
            // Flooded lowland around the Gate: the sea took the lower terraces, so what is left are
            // stone-rimmed basins with the old paving half-sunk in them, not random discs of water paint.
            FloodedTerrace(root, new Vector3(-13.5f, 0f, -8f), 5.2f, 3.6f);
            FloodedTerrace(root, new Vector3(12.5f, 0f, -7.5f), 4.6f, 3.2f);
            FloodedTerrace(root, new Vector3(2.5f, 0f, -13.5f), 6.4f, 4.2f);
        }

        /// A sunken, stone-rimmed basin left by the drowned lower terrace: water just under the kerb,
        /// a few paving blocks still standing in it.
        static void FloodedTerrace(Transform root, Vector3 c, float w, float d)
        {
            var g = new GameObject("FloodedTerrace").transform;
            g.SetParent(root, false);
            g.localPosition = c;
            var stone = Art.Textured("rock_wall_08", new Color(0.76f, 0.72f, 0.64f));
            var wet = Art.Ghost(new Color(0.05f, 0.27f, 0.31f, 0.74f));
            Art.Cube(g, new Vector3(0f, 0.04f, 0f), new Vector3(w - 0.55f, 0.03f, d - 0.55f), wet);
            for (int s = -1; s <= 1; s += 2)
            {
                Art.Cube(g, new Vector3(0f, 0.12f, s * d * 0.5f), new Vector3(w, 0.24f, 0.30f), stone);
                Art.Cube(g, new Vector3(s * w * 0.5f, 0.12f, 0f), new Vector3(0.30f, 0.24f, d), stone);
                for (int i = -1; i <= 1; i += 2)
                    Art.Cube(g, new Vector3(i * w * 0.5f, 0.14f, s * d * 0.5f), new Vector3(0.46f, 0.28f, 0.46f), stone);
            }
            var rng = new System.Random(91 + (int)(c.x * 7f + c.z * 13f));
            for (int i = 0; i < 3; i++)
            {
                float x = (float)(rng.NextDouble() - 0.5) * (w - 1.6f);
                float z = (float)(rng.NextDouble() - 0.5) * (d - 1.4f);
                float bw = 0.5f + (float)rng.NextDouble() * 0.5f, bd = 0.4f + (float)rng.NextDouble() * 0.4f;
                Art.Cube(g, new Vector3(x, 0.055f, z), new Vector3(bw, 0.13f, bd), stone,
                    new Vector3((float)rng.NextDouble() * 8f - 4f, (float)rng.NextDouble() * 40f, (float)rng.NextDouble() * 8f - 4f));
            }
            Art.Cyl(g, new Vector3(w * 0.22f, 0.06f, -d * 0.16f), new Vector3(0.9f, 0.01f, 0.7f), Art.Ghost(new Color(0.16f, 0.42f, 0.24f, 0.5f)));
        }

        static void Path(Transform root, Vector2 a, Vector2 b, float width = 3.4f)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            float yaw = -Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            var mid = (a + b) * 0.5f;
            Art.Cube(root, new Vector3(mid.x, 0.02f, mid.y), new Vector3(len, 0.06f, width), Art.Mat(new Color(0.66f, 0.58f, 0.44f)), new Vector3(0, yaw, 0));
        }

        static void Paths(Transform root)
        {
            Path(root, new Vector2(0, 4), new Vector2(60, 32));
            Path(root, new Vector2(0, 0), new Vector2(70, -52));
            Path(root, new Vector2(0, 4), new Vector2(-45, 52));
            Path(root, new Vector2(0, 0), new Vector2(-22, -18));
            Path(root, new Vector2(-22, -18), new Vector2(-55, -28));
            Path(root, new Vector2(-55, -28), new Vector2(-62, -66));
        }

        // ---------------------------------------------------------------- landmarks

        /// Stacked tiers shrinking upward: the candi profile.
        static GameObject Stepped(Transform parent, Vector3 pos, float w, float d, int tiers, float tierH, float shrink, Material m, Material trim)
        {
            var g = new GameObject("Stepped");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            float cw = w, cd = d, y = 0;
            for (int i = 0; i < tiers; i++)
            {
                Art.Cube(g.transform, new Vector3(0, y + tierH * 0.5f, 0), new Vector3(cw, tierH, cd), m);
                if (trim != null) Art.Cube(g.transform, new Vector3(0, y + tierH + 0.04f, 0), new Vector3(cw + 0.18f, 0.08f, cd + 0.18f), trim);
                y += tierH;
                cw -= shrink; cd -= shrink * (d / w);
            }
            return g;
        }

        /// A faceted crystal cluster: one tall shard with five leaning spurs, so the keystone reads as cut stone, not a glowing egg.
        static Transform Keystone(Transform parent, Vector3 pos)
        {
            var root = new GameObject("Keystone").transform;
            root.SetParent(parent, false);
            root.localPosition = pos;
            var shell = Art.Mat(Color.Lerp(Art.Crystal, new Color(0.06f, 0.34f, 0.44f), 0.35f), 0.55f, 0.95f);
            var prof = new[]
            {
                new Vector2(0.001f, -0.62f), new Vector2(0.24f, -0.55f), new Vector2(0.30f, -0.05f),
                new Vector2(0.28f, 0.42f), new Vector2(0.14f, 0.66f), new Vector2(0.001f, 0.92f),
            };
            Armor.Mk(root, MeshKit.Lathe(prof, 6, 1f, "KeystoneCore"), shell, Vector3.zero, Vector3.zero, 1.0f);
            for (int i = 0; i < 4; i++)
            {
                float ang = (i + 0.5f) / 4f * Mathf.PI * 2f;
                var dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                var shard = Armor.Mk(root, MeshKit.Lathe(prof, 6, 1f, "KeystoneSpur"), shell, dir * 0.38f + Vector3.up * 0.02f, Vector3.zero, 0.48f);
                shard.transform.localRotation = Quaternion.FromToRotation(Vector3.up, (Vector3.up + dir * 0.18f).normalized);
            }
            // A dark band around the waist gives the cluster a made, bound look instead of a crystal plant.
            Armor.Mk(root, MeshKit.Torus(0.34f, 0.035f, 24, 6), Art.Metal(new Color(0.42f, 0.34f, 0.24f), 0.4f, 0.8f), new Vector3(0, -0.12f, 0), new Vector3(90, 0, 0));
            return root;
        }

        static void DrownedGate(Transform root)
        {
            var g = new GameObject("GapuraHesperidha").transform;
            g.SetParent(root, false);
            var stone = Art.Textured("stone_tiles_02", new Color(1f, 0.96f, 0.88f));
            var trim = Art.Mat(Art.Gold, 0.35f, 0.5f);
            // Candi bentar: the split gate. Two stepped halves face each other across a gap.
            var bronze = Art.Mat(Art.Bronze, 0.1f, 0.5f);
            var recess = Art.Mat(new Color(0.15f, 0.13f, 0.12f));
            for (int side = -1; side <= 1; side += 2)
            {
                Ruins.Candi(g, new Vector3(side * 4.2f, 0, 0), 3.4f, 2.6f, 6, 1.15f, 0.42f, stone, trim, Art.Mat(Art.Bronze, 0.1f, 0.4f));
                float x = side * 2.35f;
                Art.Cube(g, new Vector3(x, 1.4f, 0), new Vector3(0.5f, 2.8f, 2.4f), stone); // inner jamb
                // The inner faces frame the passage, so they carry a tall relief, a gilt head and a bronze foot.
                Ruins.Relief(g, new Vector3(x - side * 0.26f, 1.5f, 0f), new Vector3(-side, 0, 0), 1.35f, 1.5f, stone, recess);
                Armor.Mk(g, MeshKit.RoundedBox(new Vector3(0.62f, 0.14f, 2.5f), 0.03f), trim, new Vector3(x, 2.72f, 0f), Vector3.zero, 1f);
                Armor.Mk(g, MeshKit.RoundedBox(new Vector3(0.62f, 0.24f, 2.5f), 0.04f), bronze, new Vector3(x, 0.12f, 0f), Vector3.zero, 1f);
            }
            // Keystone crystal: the penjaga that refuses to let go.
            var crystal = Keystone(g, new Vector3(0, 3.1f, 0));
            var amb = crystal.gameObject.AddComponent<Ambient>(); amb.Spin = 28f; amb.BobAmp = 0.18f; amb.BobSpeed = 1.1f;
            amb.Glow = Art.PointLight(crystal.transform, Vector3.zero, Art.Crystal, 16f, 1.8f); amb.GlowBase = 1.8f; amb.GlowAmp = 0.35f;
            // Steps up from the water, and a lantern post for the Keeper.
            var cobble = Art.Textured("cobblestone_floor_08", Color.white);
            for (int i = 0; i < 4; i++) Art.Cube(g, new Vector3(0, 0.12f + i * 0.0f, 3f + i * 1.0f), new Vector3(7.5f - i * 0.9f, 0.18f, 1f), cobble);
            Ruins.LanternPost(g, new Vector3(-3.4f, 0f, 4.2f), 2.5f, 90f, Art.Mat(Art.Wood), Art.Mat(Art.Bronze, 0.1f, 0.5f), Art.Mat(new Color(1f, 0.78f, 0.42f), 2.2f));
            // Sunken half: half-drowned pillars rising from the shoals to the south.
            var rng = new System.Random(3);
            for (int i = 0; i < 7; i++)
            {
                float x = (float)(rng.NextDouble() * 26 - 13), z = -(float)(rng.NextDouble() * 12 + 4);
                float h = 1.2f + (float)rng.NextDouble() * 2.6f;
                Ruins.Pillar(g, new Vector3(x, -0.5f, z), h > 2.2f ? false : true, 300 + i, stone, Art.Mat(Art.Violet, 1.2f), 0.55f);
            }
        }

        /// Work stations beside the gate's people, so each NPC reads as a trade rather than a bare stand.
        /// Decorative only (no colliders); coordinates sit a step off the server's NPC positions.
        static void NpcStations(Transform root)
        {
            var wood = Art.Mat(Art.Wood);
            var bronze = Art.Mat(Art.Bronze, 0.15f, 0.5f);
            var trim = Art.Mat(Art.Gold, 0.35f, 0.5f);
            var cloth = Art.Mat(Art.Cloth, 0f, 0.2f);
            var cloth2 = Art.Mat(new Color(0.20f, 0.42f, 0.44f), 0f, 0.2f);
            var clay = Art.Mat(new Color(0.55f, 0.32f, 0.20f), 0f, 0.25f);
            var lampGlow = Art.Mat(new Color(1f, 0.78f, 0.42f), 2.1f);

            // Nyai Sarimah's counter (NPC 5, 6): a four-post booth with a flared cloth roof, a loaded counter
            // and a jar rack behind it.
            var stall = new GameObject("TraderBooth").transform;
            stall.SetParent(root, false);
            stall.position = new Vector3(8.3f, 0f, 8.4f);
            stall.localRotation = Quaternion.Euler(0f, -25f, 0f);
            for (int dx = -1; dx <= 1; dx += 2)
                for (int dz = -1; dz <= 1; dz += 2)
                    Ruins.Post(stall, new Vector3(dx * 1.45f, 0f, dz * 1.05f), 2.35f, 0.11f, wood);
            Ruins.Roof(stall, new Vector3(0f, 2.30f, 0f), 2.5f, 1.15f, cloth2, 8);
            // Gilt eave board and a fringe of cloth tabs.
            Armor.Mk(stall, MeshKit.Torus(2.02f, 0.05f, 8, 4), trim, new Vector3(0f, 2.02f, 0f), Vector3.zero, 1f);
            for (int i = 0; i < 9; i++)
            {
                float a = i / 9f * Mathf.PI * 2f;
                Armor.Mk(stall, MeshKit.RoundedBox(new Vector3(0.14f, 0.24f, 0.02f), 0.01f), i % 2 == 0 ? cloth2 : trim,
                    new Vector3(Mathf.Cos(a) * 2.0f, 1.88f, Mathf.Sin(a) * 2.0f), new Vector3(0f, -a * Mathf.Rad2Deg, 4f), 1f);
            }
            // Counter: three planks with a bronze lip, and wares laid out on top.
            Armor.Mk(stall, MeshKit.RoundedBox(new Vector3(2.4f, 0.72f, 0.62f), 0.04f, 3), wood, new Vector3(0f, 0.36f, -0.72f));
            Armor.Mk(stall, MeshKit.RoundedBox(new Vector3(2.5f, 0.06f, 0.72f), 0.02f), bronze, new Vector3(0f, 0.74f, -0.72f));
            for (int i = 0; i < 3; i++) Art.Cyl(stall, new Vector3(-0.92f + i * 0.28f, 0.95f, -0.74f), new Vector3(0.10f, 0.16f, 0.10f), clay);
            Art.Cyl(stall, new Vector3(0.72f, 0.84f, -0.68f), new Vector3(0.17f, 0.035f, 0.17f), wood);
            for (int i = 0; i < 5; i++)
            {
                float a = i * 72f * Mathf.Deg2Rad;
                Art.Ball(stall, new Vector3(0.72f + Mathf.Cos(a) * 0.075f, 0.90f, -0.68f + Mathf.Sin(a) * 0.068f), Vector3.one * 0.045f,
                    Art.Mat(i % 2 == 0 ? new Color(1f, 0.6f, 0.15f) : new Color(0.7f, 0.15f, 0.12f), 0f, 0.25f));
            }
            // A bolt of cloth and a meal sack.
            var bolt = Art.Cyl(stall, new Vector3(1.02f, 0.88f, -0.70f), new Vector3(0.08f, 0.30f, 0.08f), cloth);
            bolt.transform.localEulerAngles = new Vector3(0f, 0f, 90f);
            Armor.Mk(stall, MeshKit.RoundedBox(new Vector3(0.30f, 0.22f, 0.26f), 0.08f), Art.Mat(new Color(0.62f, 0.55f, 0.38f), 0f, 0.2f),
                new Vector3(-0.10f, 0.82f, -0.72f), new Vector3(0f, 12f, 0f), 1f);
            // Crates and a jar rack behind the counter.
            for (int i = 0; i < 3; i++)
            {
                Armor.Mk(stall, MeshKit.RoundedBox(new Vector3(0.62f, 0.52f, 0.58f), 0.05f, 3), wood,
                    new Vector3(-1.55f + i * 0.68f, 0.26f + (i == 1 ? 0.28f : 0f), 1.15f), new Vector3(0f, i * 18f, 0f), 1f);
            }
            for (int i = 0; i < 3; i++)
                Art.Cyl(stall, new Vector3(1.62f, 0.65f + i * 0.26f, 0.95f), new Vector3(0.13f, 0.10f, 0.13f), clay);
            Art.PointLight(stall, new Vector3(0f, 1.75f, -0.3f), new Color(1f, 0.78f, 0.42f), 7f, 0.9f);

            // Pande Wreda's working corner (NPC -6, 3): anvil, quench barrel and a tool rack.
            var smith = new GameObject("VeinForge").transform;
            smith.SetParent(root, false);
            smith.position = new Vector3(-9.2f, 0f, 4.2f);
            // Stone block, iron waist and a horned anvil.
            Armor.Mk(smith, MeshKit.RoundedBox(new Vector3(0.68f, 0.48f, 0.58f), 0.05f, 3), Art.Textured("rock_wall_08", Color.white), new Vector3(0f, 0.24f, 0f));
            Armor.Mk(smith, MeshKit.RoundedBox(new Vector3(0.34f, 0.22f, 0.28f), 0.04f, 3), Art.Metal(new Color(0.22f, 0.22f, 0.24f), 0.7f, 0.45f), new Vector3(0f, 0.58f, 0f));
            Armor.Mk(smith, MeshKit.RoundedBox(new Vector3(0.92f, 0.16f, 0.30f), 0.05f, 3), Art.Metal(new Color(0.30f, 0.30f, 0.33f), 0.75f, 0.4f), new Vector3(0f, 0.74f, 0f));
            Armor.Mk(smith, MeshKit.Lathe(new[] { new Vector2(0.10f, 0.04f), new Vector2(0.05f, 0.12f), new Vector2(0.01f, 0.20f) }, 8, 1f, "AnvilHorn"),
                Art.Metal(new Color(0.30f, 0.30f, 0.33f), 0.75f, 0.4f), new Vector3(0.52f, 0.78f, 0f), new Vector3(0f, 0f, -90f), 1f);
            // A hammer across the face.
            Armor.Mk(smith, MeshKit.RoundedBox(new Vector3(0.06f, 0.06f, 0.52f), 0.02f), wood, new Vector3(-0.18f, 0.85f, 0f), new Vector3(0f, 28f, 0f));
            Armor.Mk(smith, MeshKit.RoundedBox(new Vector3(0.16f, 0.12f, 0.12f), 0.03f), bronze, new Vector3(-0.18f, 0.85f, -0.24f), new Vector3(0f, 28f, 0f));
            // Quench barrel: staves, two bronze hoops and dark water.
            var barrel = new GameObject("Quench").transform; barrel.SetParent(smith, false); barrel.localPosition = new Vector3(-0.95f, 0f, -0.35f);
            Art.Cyl(barrel, new Vector3(0f, 0.32f, 0f), new Vector3(0.30f, 0.32f, 0.30f), wood);
            Art.Cyl(barrel, new Vector3(0f, 0.63f, 0f), new Vector3(0.28f, 0.015f, 0.28f), Art.Metal(new Color(0.06f, 0.10f, 0.12f), 0.1f, 0.2f));
            for (int i = 0; i < 2; i++) Art.Cyl(barrel, new Vector3(0f, 0.18f + i * 0.34f, 0f), new Vector3(0.315f, 0.025f, 0.315f), bronze);
            // Tool rack: iron tongs and a rake of hammers.
            Armor.Mk(smith, MeshKit.RoundedBox(new Vector3(0.08f, 1.5f, 0.08f), 0.02f), wood, new Vector3(1.05f, 0.75f, 0.55f));
            Armor.Mk(smith, MeshKit.RoundedBox(new Vector3(0.08f, 1.5f, 0.08f), 0.02f), wood, new Vector3(1.85f, 0.75f, 0.55f));
            Armor.Mk(smith, MeshKit.RoundedBox(new Vector3(0.88f, 0.07f, 0.07f), 0.02f), wood, new Vector3(1.45f, 1.34f, 0.55f));
            for (int i = 0; i < 3; i++)
            {
                float x = 1.16f + i * 0.28f;
                Armor.Mk(smith, MeshKit.RoundedBox(new Vector3(0.04f, 0.58f, 0.04f), 0.01f), bronze, new Vector3(x, 1.02f, 0.55f), new Vector3(0f, 0f, 6f - i * 5f));
                Armor.Mk(smith, MeshKit.RoundedBox(new Vector3(0.14f, 0.11f, 0.10f), 0.02f), Art.Metal(new Color(0.26f, 0.25f, 0.26f), 0.7f, 0.45f), new Vector3(x, 0.73f, 0.55f));
            }
            Art.PointLight(smith, new Vector3(0.3f, 1.1f, 0f), new Color(1f, 0.52f, 0.22f), 6f, 1.4f);

            // Ki Sena's watch (NPC -5, -3): a spear rack and two leaning warden shields.
            var watch = new GameObject("WardenStand").transform; watch.SetParent(root, false); watch.position = new Vector3(-8.4f, 0f, -3.4f);
            Armor.Mk(watch, MeshKit.RoundedBox(new Vector3(0.10f, 1.8f, 0.10f), 0.03f), wood, new Vector3(-0.55f, 0.9f, 0f));
            Armor.Mk(watch, MeshKit.RoundedBox(new Vector3(0.10f, 1.8f, 0.10f), 0.03f), wood, new Vector3(0.55f, 0.9f, 0f));
            Armor.Mk(watch, MeshKit.RoundedBox(new Vector3(1.30f, 0.09f, 0.09f), 0.03f), wood, new Vector3(0f, 1.62f, 0f));
            for (int i = 0; i < 3; i++)
            {
                float x = -0.36f + i * 0.36f;
                Art.Cyl(watch, new Vector3(x, 0.95f, 0f), new Vector3(0.035f, 1.05f, 0.035f), wood);
                Armor.Mk(watch, MeshKit.Lathe(new[] { new Vector2(0.03f, -0.14f), new Vector2(0.09f, 0.04f), new Vector2(0.02f, 0.22f) }, 6, 1f, "SpearTip"),
                    bronze, new Vector3(x, 2.02f, 0f), Vector3.zero, 1f);
            }
            for (int i = 0; i < 2; i++)
            {
                // Upright shields leaning on the rack, face out: a round board with a gilt rim and a raised boss.
                var shield = Armor.Mk(watch, MeshKit.RoundedBox(new Vector3(0.82f, 0.94f, 0.09f), 0.38f, 5),
                    Art.Metal(new Color(0.36f, 0.34f, 0.30f), 0.5f, 0.45f), new Vector3(-0.62f + i * 0.62f, 0.48f, 0.36f), new Vector3(8f, i == 0 ? 8f : -8f, 0f), 1f);
                Armor.Mk(shield.transform, MeshKit.Torus(0.40f, 0.035f, 24, 4), bronze, new Vector3(0f, 0f, -0.055f), new Vector3(90f, 0f, 0f), 1f);
                Armor.Mk(shield.transform, MeshKit.Lathe(new[] { new Vector2(0.10f, 0f), new Vector2(0.10f, 0.05f), new Vector2(0.001f, 0.09f) }, 12, 1f, "ShieldBoss"),
                    bronze, new Vector3(0f, 0f, -0.045f), new Vector3(-90f, 0f, 0f), 1f);
            }

            // Dyah Adhisti's reading stand (NPC -3, 5): a sloped lectern with scrolls and a small candle.
            var lectern = new GameObject("KeeperLectern").transform; lectern.SetParent(root, false); lectern.position = new Vector3(-1.2f, 0f, 6.6f);
            for (int dx = -1; dx <= 1; dx += 2)
                Armor.Mk(lectern, MeshKit.RoundedBox(new Vector3(0.08f, 0.95f, 0.08f), 0.02f), wood, new Vector3(dx * 0.34f, 0.47f, 0f));
            Armor.Mk(lectern, MeshKit.RoundedBox(new Vector3(0.86f, 0.08f, 0.52f), 0.02f), wood, new Vector3(0f, 0.98f, 0f), new Vector3(32f, 0f, 0f));
            Armor.Mk(lectern, MeshKit.RoundedBox(new Vector3(0.50f, 0.025f, 0.30f), 0.01f), Art.Mat(new Color(0.86f, 0.82f, 0.68f), 0f, 0.05f),
                new Vector3(0f, 1.03f, -0.03f), new Vector3(32f, -4f, 0f));
            var scroll = Art.Cyl(lectern, new Vector3(-0.30f, 1.04f, -0.02f), new Vector3(0.045f, 0.30f, 0.045f), cloth);
            scroll.transform.localEulerAngles = new Vector3(0f, 0f, 90f);
            Art.Cyl(lectern, new Vector3(0.36f, 1.04f, 0.10f), new Vector3(0.035f, 0.06f, 0.035f), clay);
            Art.Ball(lectern, new Vector3(0.36f, 1.12f, 0.10f), Vector3.one * 0.026f, lampGlow);
        }

        static void ReactorHall(Transform root)
        {
            var g = new GameObject("BalaiReaktorArdhana").transform;
            g.SetParent(root, false);
            g.localPosition = new Vector3(60, 0, 32);
            var stone = Art.Textured("stone_tiles_02", new Color(1f, 0.96f, 0.88f));
            var bronze = Art.Mat(Art.Bronze, 0.1f, 0.5f);
            var trim = Art.Mat(Art.Gold, 0.4f, 0.5f);
            // Candi terraces carry a grown reactor.
            Ruins.Candi(g, new Vector3(0, 0, 0), 16f, 16f, 4, 1.1f, 3.2f, stone, trim, bronze);
            // A cut crystal spindle in a bronze cradle, not a plain glowing ball: faceted profile, waist collar and
            // four claws rising from the candi top to hold it.
            var core = new GameObject("ReactorCore").transform;
            core.SetParent(g, false);
            core.localPosition = new Vector3(0, 6.2f, 0);
            var shell = Art.Mat(Art.Crystal, 1.8f, 0.9f);
            var spindle = new[]
            {
                new Vector2(0.001f, -1.30f), new Vector2(0.62f, -1.12f), new Vector2(0.98f, -0.42f),
                new Vector2(1.04f, 0.10f), new Vector2(0.86f, 0.62f), new Vector2(0.46f, 1.12f), new Vector2(0.001f, 1.38f),
            };
            Armor.Mk(core, MeshKit.Lathe(spindle, 8, 1f, "ReactorSpindle"), shell, Vector3.zero, Vector3.zero, 1f);
            Armor.Mk(core, MeshKit.Torus(1.06f, 0.06f, 28, 6), Art.Mat(Art.Bronze, 0.15f, 0.7f), new Vector3(0, 0.06f, 0), new Vector3(90f, 0f, 0f), 1f);
            for (int i = 0; i < 4; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 0.5f;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                var from = dir * 1.72f + Vector3.down * 1.8f;   // foot on the candi's top tier
                var to = dir * 1.06f + Vector3.up * 0.06f;      // grip on the collar
                var claw = Armor.Mk(core, MeshKit.TaperedCapsule(0.10f, 0.18f, (to - from).magnitude, 6, 1), Art.Mat(Art.Bronze, 0.12f, 0.7f), to, Vector3.zero, 1f);
                claw.transform.localRotation = Quaternion.FromToRotation(Vector3.up, to - from);
            }
            var ca = core.gameObject.AddComponent<Ambient>(); ca.PulseAmp = 0.07f; ca.BobAmp = 0.12f;
            ca.Glow = Art.PointLight(core, Vector3.zero, Art.Crystal, 26f, 2.2f); ca.GlowBase = 2.2f; ca.GlowAmp = 0.4f;
            // Three gimbal rings around the spindle, not solid gold plates through it.
            for (int i = 0; i < 3; i++)
            {
                var ring = Armor.Mk(g, MeshKit.Torus(1.72f - i * 0.22f, 0.055f, 40, 5), Art.Metal(Art.Gold, 0.55f, 0.85f),
                    new Vector3(0, 6.2f + (i - 1) * 0.46f, 0), new Vector3(i == 1 ? 76f : 0f, 0f, i == 2 ? 68f : 0f), 1f);
                ring.AddComponent<Ambient>().Spin = (i % 2 == 0 ? 1 : -1) * (40f + i * 25f);
            }
            // Conduits: vine-grid power lines from the core to the corners.
            for (int i = 0; i < 4; i++)
            {
                float a = (45 + i * 90) * Mathf.Deg2Rad;
                var tip = new Vector3(Mathf.Cos(a) * 9f, 0.2f, Mathf.Sin(a) * 9f);
                var from = new Vector3(0, 5.6f, 0);
                var mid = (from + tip) * 0.5f;
                var line = Art.Cyl(g, mid, new Vector3(0.12f, (from - tip).magnitude * 0.5f, 0.12f), Art.Mat(Art.Crystal, 1.2f));
                line.transform.up = (from - tip).normalized;
            }
            // Mahes' workshop: a joglo pavilion with a pyramid roof.
            var w = new GameObject("Workshop").transform;
            w.SetParent(g, false);
            w.localPosition = new Vector3(-9f, 0, -3f);
            for (int dx = -1; dx <= 1; dx += 2)
                for (int dz = -1; dz <= 1; dz += 2)
                    Ruins.Post(w, new Vector3(dx * 2.6f, 0, dz * 2.2f), 3.0f, 0.2f, Art.Mat(Art.Wood));
            Art.Cube(w, new Vector3(0, 3.05f, 0), new Vector3(6.3f, 0.2f, 5.4f), Art.Mat(Art.Wood));
            // A two-tier joglo roof, not a single red pyramid: the workshop belongs to the same temple language.
            Ruins.TieredRoof(w, new Vector3(0, 3.15f, 0), 5.2f, 4.4f, 2, 0.80f, 0.92f,
                Art.Mat(new Color(0.46f, 0.20f, 0.15f), 0f, 0.35f), Art.Mat(new Color(0.62f, 0.34f, 0.18f), 0f, 0.4f));
            Art.Cube(w, new Vector3(0, 0.55f, 0), new Vector3(3.4f, 0.8f, 1.2f), Art.Mat(Art.Bronze)); // workbench
            // The Weeping Core itself is drawn by `VeinNode` from the server's node list, in the courtyard at
            // (60,43): the old bespoke orb here sat inside the candi's solid tiers where nobody could see it.
        }

        /// A crystal-fruit tree: a leaning timber trunk, three branches and clusters of glowing shards where the
        /// fruit hangs. Used by the Glass Orchard, where the old lattice was taught to grow instead of mine.
        static void CrystalTree(Transform parent, Vector3 pos, float height, System.Random rng, Material wood)
        {
            var root = new GameObject("CrystalTree").transform;
            root.SetParent(parent, false);
            root.localPosition = pos;
            root.localRotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
            var trunkMat = wood;
            var trunk = Art.Cyl(root, new Vector3(0f, height * 0.37f, 0f), new Vector3(0.24f, height * 0.37f, 0.24f), trunkMat);
            trunk.transform.localRotation = Quaternion.Euler((float)(rng.NextDouble() - 0.5) * 6f, 0f, (float)(rng.NextDouble() - 0.5) * 6f);
            var tips = new List<Vector3> { new Vector3(0f, height * 0.74f, 0f) };
            for (int b = 0; b < 3; b++)
            {
                float a = (b / 3f + (float)rng.NextDouble() * 0.12f) * Mathf.PI * 2f;
                var dir = new Vector3(Mathf.Cos(a) * 0.62f, 1f, Mathf.Sin(a) * 0.62f).normalized;
                float len = height * (0.34f + (float)rng.NextDouble() * 0.10f);
                var start = new Vector3(0f, height * (0.42f + b * 0.06f), 0f);
                var mid = start + dir * (len * 0.5f);
                var limb = Art.Cyl(root, mid, new Vector3(0.11f, len * 0.5f, 0.11f), trunkMat);
                limb.transform.localRotation = Quaternion.FromToRotation(Vector3.up, dir);
                tips.Add(start + dir * len);
            }
            foreach (var tip in tips)
            {
                int n = 3 + rng.Next(3);
                for (int f = 0; f < n; f++)
                {
                    var col = f % 2 == 0 ? Art.Crystal : new Color(0.95f, 0.45f, 0.75f);
                    var fr = Art.Ball(root, tip + new Vector3((float)(rng.NextDouble() - 0.5) * 0.8f, (float)rng.NextDouble() * 0.5f - 0.1f,
                        (float)(rng.NextDouble() - 0.5) * 0.8f), Vector3.one * (0.32f + (float)rng.NextDouble() * 0.18f), Art.Mat(col, 1.25f, 0.9f));
                    fr.AddComponent<Ambient>().PulseAmp = 0.1f;
                }
            }
        }

        static void GlassOrchard(Transform root)
        {
            var g = new GameObject("KebunKaca").transform;
            g.SetParent(root, false);
            g.localPosition = new Vector3(-45, 0, 55);
            var bronze = Art.Mat(Art.Bronze, 0.15f, 0.5f);
            var gilt = Art.Mat(Art.Gold, 0.45f, 0.5f);
            var wood = Art.Mat(Art.Wood);
            var soil = Art.Mat(new Color(0.16f, 0.22f, 0.13f), 0f, 0.9f);
            var rng = new System.Random(11);
            Vector3[] domes = { new Vector3(-8, 0, -2), new Vector3(7, 0, 4), new Vector3(0, 0, 11) };
            float[] sizes = { 9f, 11f, 8f };
            for (int i = 0; i < domes.Length; i++)
            {
                var d = new GameObject("OrchardBed").transform;
                d.SetParent(g, false);
                d.localPosition = domes[i];
                float R = sizes[i] * 0.5f;
                // Bronze kerb, gilt lip, dark planted soil.
                Art.Cyl(d, new Vector3(0, 0.14f, 0), new Vector3(sizes[i] + 2.2f, 0.14f, sizes[i] + 2.2f), bronze);
                Art.Cyl(d, new Vector3(0, 0.30f, 0), new Vector3(sizes[i] + 1.2f, 0.03f, sizes[i] + 1.2f), gilt);
                Art.Cyl(d, new Vector3(0, 0.32f, 0), new Vector3(sizes[i], 0.08f, sizes[i]), soil);
                Armor.Mk(d, MeshKit.Torus(R + 0.28f, 0.13f, 48, 6), bronze, new Vector3(0, 0.36f, 0), Vector3.zero, 1f);
                // Low balustrade: twelve bronze posts with gilt caps and a continuous rail.
                int posts = 12;
                for (int p = 0; p < posts; p++)
                {
                    float a0 = p / (float)posts * Mathf.PI * 2f, a1 = (p + 1) / (float)posts * Mathf.PI * 2f;
                    var p0 = new Vector3(Mathf.Cos(a0) * (R + 0.55f), 0f, Mathf.Sin(a0) * (R + 0.55f));
                    var p1 = new Vector3(Mathf.Cos(a1) * (R + 0.55f), 0f, Mathf.Sin(a1) * (R + 0.55f));
                    Art.Cyl(d, p0 + Vector3.up * 0.92f, new Vector3(0.13f, 0.9f, 0.13f), bronze);
                    Art.Ball(d, p0 + Vector3.up * 1.86f, Vector3.one * 0.16f, gilt);
                    var dir = p1 - p0;
                    Art.Cube(d, (p0 + p1) * 0.5f + Vector3.up * 1.62f, new Vector3(0.09f, 0.08f, dir.magnitude), bronze,
                        new Vector3(0, Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, 0));
                }
                // Crystal trees, planted by hand: taller in the middle, saplings at the edge.
                for (int t = 0; t < 5; t++)
                {
                    float a = (t / 5f * Mathf.PI * 2f) + (float)rng.NextDouble() * 0.5f;
                    float rr = (0.18f + (float)rng.NextDouble() * 0.52f) * R;
                    CrystalTree(d, new Vector3(Mathf.Cos(a) * rr, 0.36f, Mathf.Sin(a) * rr),
                        2.8f + (float)rng.NextDouble() * 1.5f + (t == 0 ? 0.8f : 0f), rng, wood);
                }
                // Two bronze cloches over young saplings: a cage of arched rings, so the frame reads without glass.
                for (int c = 0; c < 2; c++)
                {
                    float a = (i * 1.7f + c * 2.6f);
                    var cp = new Vector3(Mathf.Cos(a) * (R * 0.62f), 0.36f, Mathf.Sin(a) * (R * 0.62f));
                    Art.Cyl(d, cp + Vector3.up * 0.18f, new Vector3(2.1f, 0.10f, 2.1f), bronze);
                    for (int k = 0; k < 4; k++)
                        Armor.Mk(d, MeshKit.Torus(0.92f, 0.035f, 24, 4), bronze, cp + Vector3.up * 0.42f,
                            new Vector3(90f, k * 45f, 0f), 1f);
                    Armor.Mk(d, MeshKit.Torus(0.30f, 0.03f, 16, 4), gilt, cp + Vector3.up * 1.32f, Vector3.zero, 1f);
                    Art.Ball(d, cp + Vector3.up * 1.40f, Vector3.one * 0.10f, gilt);
                    CrystalTree(d, cp + Vector3.up * 0.28f, 0.85f, rng, wood);
                }
                float la = i * 2.1f;
                Ruins.LanternPost(d, new Vector3(Mathf.Cos(la) * (R + 1.4f), 0f, Mathf.Sin(la) * (R + 1.4f)), 2.2f, 0f,
                    wood, bronze, Art.Mat(new Color(1f, 0.78f, 0.42f), 2.1f));
            }
            var light = Art.PointLight(g, new Vector3(0, 4f, 3f), new Color(0.6f, 1f, 0.9f), 28f, 1.1f);
            light.gameObject.AddComponent<Ambient>().Glow = light;
            // Fireflies wander the warm air between the beds, blinking like the fruit's own glow.
            Ambience.Fireflies(g, new Vector3(0, 3f, 4f), 10f, 26, new Color(0.78f, 1f, 0.55f));
        }

        static void WhisperPier(Transform root)
        {
            var g = new GameObject("DermagaBisik").transform;
            g.SetParent(root, false);
            g.localPosition = new Vector3(70, 0, -55);
            var wood = Art.Textured("wood_planks_dirt", new Color(0.95f, 0.9f, 0.85f));
            var dark = Art.Textured("wood_planks_dirt", new Color(0.55f, 0.5f, 0.48f));
            var gilt = Art.Mat(Art.Gold, 0.4f, 0.5f);
            // Pier runs from (-8, 7) to (10, -6) local, ending at the reach point (78, -60) world.
            Vector3 a = new Vector3(-8, 0.6f, 7), b = new Vector3(10, 0.6f, -6);
            Vector3 dir = (b - a);
            float len = dir.magnitude;
            float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            var deck = Art.Cube(g, (a + b) * 0.5f, new Vector3(3.2f, 0.25f, len), wood, new Vector3(0, yaw, 0));
            deck.name = "Deck";
            Vector3 norm = dir.normalized, side = new Vector3(norm.z, 0, -norm.x);
            // Plank seams, cross joints and curb beams break up the single textured slab.
            var seam = Art.Mat(new Color(0.13f, 0.10f, 0.07f));
            for (int i = 0; i < 4; i++)
                Art.Cube(g, (a + b) * 0.5f + side * (-1.14f + i * 0.76f) + Vector3.up * 0.128f,
                    new Vector3(0.028f, 0.012f, len - 0.2f), seam, new Vector3(0, yaw, 0));
            for (float s = 1.1f; s < len; s += 2.4f)
            {
                Art.Cube(g, a + norm * s + Vector3.up * 0.128f, new Vector3(3.1f, 0.012f, 0.03f), seam, new Vector3(0, yaw, 0));
                // A darker replacement board here and there.
                if (s + 1.8f < len && ((int)(s * 10f)) % 3 == 0)
                    Art.Cube(g, a + norm * (s + 1.2f) + Vector3.up * 0.130f, new Vector3(0.62f, 0.012f, 3.05f),
                        dark, new Vector3(0, yaw, 0));
            }
            for (int k = -1; k <= 1; k += 2)
                Art.Cube(g, (a + b) * 0.5f + side * (k * 1.58f) + Vector3.up * 0.16f, new Vector3(0.15f, 0.10f, len - 0.1f), dark,
                    new Vector3(0, yaw, 0));
            // Iron cleats along both edges: the pier is worked, not just walked.
            var iron = Art.Metal(new Color(0.28f, 0.27f, 0.25f), 0.4f, 0.6f);
            for (float s = 4.5f; s < len - 1f; s += 7.5f)
                for (int k = -1; k <= 1; k += 2)
                {
                    var cb = a + norm * s + side * (k * 1.42f) + Vector3.up * 0.775f;
                    Armor.Mk(g, MeshKit.RoundedBox(new Vector3(0.38f, 0.08f, 0.16f), 0.025f), iron, cb, new Vector3(0, yaw, 0), 1f);
                    for (int e = -1; e <= 1; e += 2)
                        Art.Cyl(g, cb + new Vector3(0, 0.11f, 0) + norm * (e * 0.09f), new Vector3(0.07f, 0.14f, 0.07f), iron);
                }
            for (float s = 0; s <= len; s += 3f)
                for (int k = -1; k <= 1; k += 2)
                    Art.Cyl(g, a + norm * s + side * (k * 1.7f) + Vector3.down * 0.3f, new Vector3(0.22f, 1.2f, 0.22f), dark);
            // Rail: timber posts with gilt finials and a beam along each side, so the deck reads as a walkway.
            for (float s = 1.5f; s < len; s += 3f)
                for (int k = -1; k <= 1; k += 2)
                {
                    var p = a + norm * s + side * (k * 1.62f) + Vector3.up * 1.29f;
                    Art.Cube(g, p, new Vector3(0.15f, 1.16f, 0.15f), dark);
                    Art.Ball(g, p + Vector3.up * 0.64f, new Vector3(0.2f, 0.2f, 0.2f), gilt);
                }
            for (int k = -1; k <= 1; k += 2)
                Art.Cube(g, a + norm * (len * 0.5f) + side * (k * 1.62f) + Vector3.up * 1.83f, new Vector3(0.09f, 0.09f, len), dark, new Vector3(0, yaw, 0));
            // Cargo waiting at the shore head: lashed crates, a barrel, coiled rope and a net of the morning catch.
            for (int i = 0; i < 2; i++)
                Armor.Mk(g, MeshKit.RoundedBox(new Vector3(0.68f, 0.58f, 0.62f), 0.04f, 3), wood,
                    a + norm * (2.1f + i * 0.78f) + side * 0.92f + Vector3.up * (1.04f + (i == 1 ? 0.58f : 0f)), new Vector3(0, i * 17f - 6f, 0), 1f);
            Art.Cyl(g, a + norm * 4.2f + side * -0.98f + Vector3.up * 1.10f, new Vector3(0.46f, 0.38f, 0.46f), dark);
            for (int i = 0; i < 2; i++)
                Art.Cyl(g, a + norm * 4.2f + side * -0.98f + Vector3.up * (0.84f + i * 0.36f), new Vector3(0.475f, 0.03f, 0.475f), gilt);
            for (int i = 0; i < 3; i++)
                Armor.Mk(g, MeshKit.Torus(0.30f - i * 0.035f, 0.055f, 18, 4), Art.Mat(new Color(0.72f, 0.62f, 0.42f), 0f, 0.9f),
                    a + norm * (5.8f + i * 0.02f) + side * 1.10f + Vector3.up * (0.79f + i * 0.012f), Vector3.zero, 1f);
            Art.Ball(g, a + norm * 7.2f + side * -1.02f + Vector3.up * 0.86f, new Vector3(0.62f, 0.34f, 0.5f),
                Art.Mat(new Color(0.62f, 0.66f, 0.52f), 0f, 0.95f));
            for (float s = 3f; s <= len; s += 6f)
            {
                var hook = a + norm * s + side * 1.62f + Vector3.up * 1.78f;
                Art.Cyl(g, hook + Vector3.down * 0.16f, new Vector3(0.03f, 0.16f, 0.03f), dark);
                var lantern = Art.Ball(g, hook + Vector3.down * 0.42f, new Vector3(0.34f, 0.44f, 0.34f), Art.Mat(Art.Gold, 1.8f));
                Art.PointLight(lantern.transform, Vector3.zero, new Color(1f, 0.78f, 0.4f), 8f, 0.9f);
            }
            // Carved timber gate at the shore end of the pier.
            var gate = Ruins.Gateway(g, a + norm * 0.9f + Vector3.up * 0.72f, 2.0f, 2.9f, dark, wood);
            gate.transform.localEulerAngles = new Vector3(0, yaw, 0);
            // The shallows where the Mangrove Todak lurk: a teal lagoon laid over the shore.
            var lagoon = Art.Cyl(root, new Vector3(64, 0.07f, -46), new Vector3(30f, 0.01f, 30f), Art.Ghost(new Color(0.10f, 0.55f, 0.62f, 0.62f)));
            lagoon.name = "Lagoon";
            Art.Cyl(root, new Vector3(64, 0.075f, -46), new Vector3(33f, 0.01f, 33f), Art.Ghost(new Color(0.55f, 0.85f, 0.85f, 0.18f)));
            // The whisper spot at the pier's end: a faint ring where the hull-song is clearest.
            var ring = Art.Cyl(g, b + Vector3.up * 0.76f, new Vector3(4f, 0.01f, 4f), Art.Ghost(new Color(0.4f, 1f, 0.95f, 0.22f)));
            ring.AddComponent<Ambient>().PulseAmp = 0.12f;
            // Gong on a frame (Sriwijaya whisper-gong).
            Art.Cube(g, b + new Vector3(0.0f, 2.0f, 0.4f), new Vector3(0.12f, 2.4f, 0.12f), dark);
            Art.Cube(g, b + new Vector3(1.2f, 2.0f, 0.4f), new Vector3(0.12f, 2.4f, 0.12f), dark);
            Art.Cube(g, b + new Vector3(0.6f, 3.2f, 0.4f), new Vector3(1.4f, 0.12f, 0.12f), dark);
            Art.Cyl(g, b + new Vector3(0.6f, 2.3f, 0.4f), new Vector3(0.8f, 0.04f, 0.8f), Art.Mat(Art.Gold, 0.5f, 0.8f), new Vector3(90, 0, 0));
            // A pinisi schooner moored at the pier: two masts, layered sails, a curved prow.
            var boat = new GameObject("Pinisi").transform;
            boat.SetParent(g, false);
            boat.localPosition = new Vector3(-9f, -0.3f, -6f);
            boat.localEulerAngles = new Vector3(0, 70, 0);
            Art.Cube(boat, new Vector3(0, 0.6f, 0), new Vector3(3.2f, 1.4f, 11f), Art.Mat(new Color(0.34f, 0.22f, 0.13f)));
            // Deck planks, side strakes and gunwales: the hull is a working pinisi, not a floating box.
            Art.Cube(boat, new Vector3(0, 1.33f, 0), new Vector3(2.96f, 0.09f, 10.5f), Art.Mat(new Color(0.60f, 0.44f, 0.28f)));
            for (int k = -1; k <= 1; k += 2)
            {
                for (int j = 0; j < 3; j++)
                    Art.Cube(boat, new Vector3(k * 1.615f, 0.28f + j * 0.34f, 0f), new Vector3(0.04f, 0.055f, 10.6f), Art.Mat(new Color(0.24f, 0.15f, 0.09f)));
                Art.Cube(boat, new Vector3(k * 1.56f, 1.46f, 0f), new Vector3(0.12f, 0.20f, 10.4f), Art.Mat(new Color(0.42f, 0.28f, 0.17f)));
            }
            for (int i = 0; i < 4; i++)
                Art.Cube(boat, new Vector3(0, 1.40f, -4.2f + i * 2.8f), new Vector3(2.86f, 0.035f, 0.08f), Art.Mat(new Color(0.36f, 0.25f, 0.16f)));
            Art.Cube(boat, new Vector3(0, 1.0f, 6f), new Vector3(2.2f, 1.6f, 2.4f), Art.Mat(new Color(0.34f, 0.22f, 0.13f)), new Vector3(-25, 0, 0));
            Art.Cube(boat, new Vector3(0, 1.4f, -4.6f), new Vector3(2.6f, 1.8f, 2.2f), Art.Mat(new Color(0.40f, 0.26f, 0.15f)));
            // Cabin roofs with a gilt ridge, and the stern lantern every pinisi carries home.
            Art.Cube(boat, new Vector3(0, 1.93f, 6.16f), new Vector3(2.5f, 0.12f, 2.6f), Art.Mat(Art.Wood), new Vector3(-25f, 0f, 0f));
            Art.Cube(boat, new Vector3(0, 2.38f, -4.6f), new Vector3(2.9f, 0.12f, 2.5f), Art.Mat(Art.Wood));
            Art.Cube(boat, new Vector3(0, 2.47f, -4.6f), new Vector3(2.95f, 0.05f, 0.10f), gilt);
            Art.Cyl(boat, new Vector3(0, 2.55f, -5.55f), new Vector3(0.06f, 0.55f, 0.06f), Art.Metal(new Color(0.24f, 0.20f, 0.16f), 0.6f, 0.5f));
            var sternLamp = Art.Ball(boat, new Vector3(0, 3.18f, -5.55f), new Vector3(0.34f, 0.44f, 0.34f), Art.Mat(Art.Gold, 1.8f));
            Art.PointLight(sternLamp.transform, Vector3.zero, new Color(1f, 0.78f, 0.4f), 7f, 0.8f);
            for (int i = 0; i < 3; i++)
                Armor.Mk(boat, MeshKit.Torus(0.26f - i * 0.03f, 0.045f, 16, 4), Art.Mat(new Color(0.72f, 0.62f, 0.42f), 0f, 0.9f),
                    new Vector3(0.75f, 1.40f + i * 0.008f, -1.7f), Vector3.zero, 1f);
            // Lit cloth, not translucent glass: the unlit Ghost material flattened the billow into a flat plane.
            var sail = Art.Mat(new Color(1f, 0.95f, 0.84f), 0.12f, 0.05f);
            var sail2 = Art.Mat(new Color(0.92f, 0.40f, 0.16f), 0.12f, 0.05f);
            for (int m = 0; m < 2; m++)
            {
                float z = m == 0 ? 1.8f : -1.6f;
                Art.Cyl(boat, new Vector3(0, 5f, z), new Vector3(0.18f, 5f, 0.18f), Art.Mat(Art.Wood));
                // Billowing gaff sails and their booms, so the pinisi reads as a ship under sail rather than two flags.
                Armor.Mk(boat, MeshKit.Sail(3.0f, 2.25f, 3.35f, m == 0 ? 0.42f : -0.36f, 10, 7, "PinisiSail"), sail,
                    new Vector3(0, 2.58f, z + 0.05f), Vector3.zero, 1f);
                Armor.Mk(boat, MeshKit.Sail(2.1f, 1.45f, 2.1f, m == 0 ? 0.28f : -0.24f, 8, 6, "PinisiTopSail"), sail2,
                    new Vector3(0, 5.96f, z + 0.05f), Vector3.zero, 1f);
                Art.Cube(boat, new Vector3(0, 2.56f, z + 0.05f), new Vector3(0.10f, 0.09f, 3.1f), Art.Mat(Art.Wood));
                Art.Cube(boat, new Vector3(0, 5.94f, z + 0.05f), new Vector3(0.09f, 0.08f, 2.35f), Art.Mat(Art.Wood));
                Art.Cube(boat, new Vector3(0, 8.09f, z + 0.05f), new Vector3(0.07f, 0.07f, 1.60f), Art.Mat(Art.Wood));
            }
            // Gilt sheer strake and a carved rising prow, the pinisi's one piece of show.
            for (int k = -1; k <= 1; k += 2)
                Art.Cube(boat, new Vector3(k * 1.62f, 1.06f, 0), new Vector3(0.06f, 0.12f, 9.2f), gilt);
            Art.Cyl(boat, new Vector3(0, 2.0f, 6.6f), new Vector3(0.14f, 1.4f, 0.14f), Art.Mat(new Color(0.34f, 0.22f, 0.13f)), new Vector3(-18, 0, 0));
            Art.Cube(boat, new Vector3(0, 2.82f, 6.78f), new Vector3(0.34f, 0.34f, 0.12f), gilt, new Vector3(-18, 0, 45));
            for (int k = -1; k <= 1; k += 2)
                Art.Cube(boat, new Vector3(k * 0.45f, 2.4f, 6.62f), new Vector3(0.75f, 0.09f, 0.12f), gilt, new Vector3(-18, 0, k * 24));
            // Mooring bollard at the pier head, banded in gold and wrapped with rope.
            Art.Cyl(g, b + side * -1.3f + Vector3.up * 0.55f, new Vector3(0.34f, 0.42f, 0.34f), dark);
            Armor.Mk(g, MeshKit.Torus(0.2f, 0.05f, 16, 6), Art.Mat(Art.Cloth), b + side * -1.3f + Vector3.up * 0.98f, Vector3.zero, 1f);
            // Nets drying on poles near Lintang.
            for (int i = 0; i < 3; i++)
            {
                Art.Cyl(g, new Vector3(3.5f + i * 2.2f, 1.0f, 3.5f), new Vector3(0.1f, 1.0f, 0.1f), dark);
            }
            Art.Cube(g, new Vector3(5.7f, 1.4f, 3.5f), new Vector3(4.6f, 1.2f, 0.04f), Art.Ghost(new Color(0.78f, 0.74f, 0.6f, 0.45f)));
        }

        static void UnfinishedRing(Transform root)
        {
            var g = new GameObject("CincinTakSelesai").transform;
            g.SetParent(root, false);
            g.localPosition = new Vector3(-62, 0, -68);
            var dark = Art.Textured("rock_wall_08", new Color(0.82f, 0.74f, 0.95f));
            var rune = Art.Mat(Art.Violet, 1.3f);
            var bronze = Art.Mat(Art.Bronze, 0.2f, 0.5f);
            var paving = Art.Textured("rock_wall_08", new Color(0.55f, 0.50f, 0.62f));
            // The ring floor: a low stone drum, a darker inlaid centre and bronze rings that pick out the old geometry.
            Art.Cyl(g, new Vector3(0, 0.14f, 0), new Vector3(34f, 0.14f, 34f), Art.Mat(new Color(0.22f, 0.20f, 0.24f)));
            Art.Cyl(g, new Vector3(0, 0.27f, 0), new Vector3(31f, 0.05f, 31f), paving);
            Art.Cyl(g, new Vector3(0, 0.30f, 0), new Vector3(19f, 0.025f, 19f), Art.Mat(new Color(0.34f, 0.30f, 0.36f), 0f, 0.7f));
            Armor.Mk(g, MeshKit.Torus(16.9f, 0.14f, 64, 6), bronze, new Vector3(0, 0.33f, 0), Vector3.zero, 1f);
            Armor.Mk(g, MeshKit.Torus(9.5f, 0.09f, 48, 5), rune, new Vector3(0, 0.34f, 0), Vector3.zero, 1f);
            // Four raised stones that shelter from the ring-burn, at the server's safe platforms (zone.rs, r 4.5):
            // (-82,-72), (-42,-72), (-62,-92), (-62,-48) in world space, so local to this ring at (-62,-68).
            foreach (var (sx, sz) in new[] { (-20f, -4f), (20f, -4f), (0f, -24f), (0f, 20f) })
            {
                Art.Cyl(g, new Vector3(sx, 0.55f, sz), new Vector3(9f, 1.1f, 9f), dark);
                Art.Cyl(g, new Vector3(sx, 1.12f, sz), new Vector3(8.6f, 0.06f, 8.6f), paving);
                Armor.Mk(g, MeshKit.Torus(4.3f, 0.08f, 40, 4), bronze, new Vector3(sx, 1.2f, sz), Vector3.zero, 1f);
            }
            var rng = new System.Random(5);
            // Twelve pillars; three arcs of the ring were never finished.
            var brokenAt = new bool[12];
            for (int i = 0; i < 12; i++) brokenAt[i] = rng.NextDouble() < 0.4;
            for (int i = 0; i < 12; i++)
            {
                float a = i * 30f * Mathf.Deg2Rad;
                // A rune inlay from the dais to each pillar, so the empty floor reads as a plan, not a plain slab.
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Art.Cube(g, dir * 9f + Vector3.up * 0.32f, new Vector3(0.20f, 0.02f, 13.4f), i % 3 == 0 ? rune : bronze,
                    new Vector3(0, Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, 0));
                if (i >= 3 && i <= 5) continue; // the unfinished gap
                var p = new Vector3(Mathf.Cos(a) * 14f, 0, Mathf.Sin(a) * 14f);
                Ruins.Pillar(g, p, brokenAt[i], 100 + i, dark, rune);
                if (brokenAt[i])
                {
                    // Fallen drums and chips at the foot of a broken pillar.
                    for (int r = 0; r < 4; r++)
                    {
                        float rr = 0.8f + (float)rng.NextDouble() * 1.4f, ar = (float)rng.NextDouble() * Mathf.PI * 2f;
                        Armor.Mk(g, MeshKit.RoundedBox(new Vector3(0.7f + (float)rng.NextDouble() * 0.6f, 0.35f, 0.6f), 0.08f, 3), dark,
                            p + new Vector3(Mathf.Cos(ar) * rr, 0.28f, Mathf.Sin(ar) * rr), new Vector3(0, (float)rng.NextDouble() * 90f, 0), 1f);
                    }
                }
                int n = i + 1;
                if (!brokenAt[i] && n < 12 && !(n >= 3 && n <= 5) && !brokenAt[n])
                {
                    float a2 = n * 30f * Mathf.Deg2Rad;
                    Ruins.Lintel(g, p + Vector3.up * 7.6f, new Vector3(Mathf.Cos(a2) * 14f, 7.6f, Mathf.Sin(a2) * 14f), dark, rune);
                }
            }
            // Meru tower ruin at the heart: stacked tiers, like a Balinese shrine.
            Ruins.Meru(g, new Vector3(0, 0.1f, 0), 4, 3.4f, dark, Art.Mat(new Color(0.16f, 0.13f, 0.2f), 0f, 0.35f), rune);
            // The unfinished crown: a faceted shard of raw lattice, split and still turning, where the shrine's
            // finial should be. It is the same cut-crystal language as the Gate's keystone, in the Ring's violet.
            var shard = new GameObject("RingCore").transform;
            shard.SetParent(g, false);
            shard.localPosition = new Vector3(0, 10.5f, 0);
            var coreMat = Art.Mat(new Color(0.95f, 0.30f, 0.65f), 1.7f, 0.9f);
            var prof = new[]
            {
                new Vector2(0.001f, -1.15f), new Vector2(0.30f, -0.95f), new Vector2(0.42f, 0f),
                new Vector2(0.28f, 0.75f), new Vector2(0.001f, 1.45f),
            };
            Armor.Mk(shard, MeshKit.Lathe(prof, 6, 1f, "RingShard"), coreMat, Vector3.zero, Vector3.zero, 1f);
            for (int s = 0; s < 4; s++)
            {
                float a = (s + 0.5f) / 4f * Mathf.PI * 2f;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                var spur = Armor.Mk(shard, MeshKit.Lathe(prof, 6, 1f, "RingSpur"), coreMat, dir * 0.5f + Vector3.down * 0.15f, Vector3.zero, 0.45f);
                spur.transform.localRotation = Quaternion.FromToRotation(Vector3.up, (Vector3.up * 0.7f + dir).normalized);
            }
            var ca = shard.gameObject.AddComponent<Ambient>(); ca.Spin = 18f; ca.PulseAmp = 0.12f; ca.BobAmp = 0.15f;
            ca.Glow = Art.PointLight(shard, Vector3.zero, new Color(0.9f, 0.25f, 0.6f), 34f, 2.0f); ca.GlowBase = 2.0f; ca.GlowAmp = 0.6f;
            // A fallen lintel in the unfinished gap, lying along the chord where the next arc should have risen.
            float ga = 4f * 30f * Mathf.Deg2Rad;
            Art.Cube(g, new Vector3(Mathf.Cos(ga) * 11f, 0.36f, Mathf.Sin(ga) * 11f), new Vector3(0.8f, 0.8f, 5.4f), dark,
                new Vector3(0, ga * Mathf.Rad2Deg + 90f, 0));
        }

        static void DesertersCamp(Transform root)
        {
            var g = new GameObject("Camp").transform;
            g.SetParent(root, false);
            g.localPosition = new Vector3(-55, 0, -28);
            var cloth = Art.Mat(new Color(0.55f, 0.24f, 0.16f));
            var cloth2 = Art.Mat(new Color(0.72f, 0.62f, 0.44f));
            for (int i = 0; i < 5; i++)
            {
                float a = i * 72f * Mathf.Deg2Rad + 0.3f;
                Ruins.Tent(g, new Vector3(Mathf.Cos(a) * 9.5f, 0, Mathf.Sin(a) * 9.5f), 2.6f, 3.0f, i % 2 == 0 ? cloth : cloth2, Art.Mat(new Color(0.85f, 0.75f, 0.5f)), Art.Mat(Art.Wood), -a * Mathf.Rad2Deg + 90f);
            }
            for (int i = 0; i < 3; i++) Art.Cyl(g, new Vector3(-0.6f + i * 0.6f, 0.2f, 0), new Vector3(0.18f, 0.7f, 0.18f), Art.Mat(Art.Wood), new Vector3(0, 0, 90 + i * 25));
            var fire = Fire.Build(g, new Vector3(0, 0.3f, 0), 0.9f, Art.Mat(new Color(1f, 0.55f, 0.15f), 2.4f));
            var fa = fire.AddComponent<Ambient>(); fa.PulseAmp = 0.18f;
            fa.Glow = Art.PointLight(fire.transform, new Vector3(0, 0.6f, 0), new Color(1f, 0.6f, 0.25f), 16f, 1.6f); fa.GlowBase = 1.6f; fa.GlowAmp = 0.5f;
            // A cook's tripod over the fire, with a sooted pot and a ladle hanging from the hook.
            var iron = Art.Metal(new Color(0.20f, 0.20f, 0.22f), 0.7f, 0.5f);
            for (int i = 0; i < 3; i++)
            {
                float a = i / 3f * Mathf.PI * 2f + 0.4f;
                var foot = new Vector3(Mathf.Cos(a) * 1.05f, 0.1f, Mathf.Sin(a) * 1.05f);
                var top = new Vector3(0f, 2.15f, 0f);
                var rod = Art.Cyl(g, (foot + top) * 0.5f, new Vector3(0.045f, (top - foot).magnitude * 0.5f, 0.045f), Art.Mat(Art.Wood));
                rod.transform.localRotation = Quaternion.FromToRotation(Vector3.up, (top - foot).normalized);
            }
            Art.Cyl(g, new Vector3(0, 2.05f, 0), new Vector3(0.035f, 0.42f, 0.035f), iron);
            var pot = Art.Ball(g, new Vector3(0, 1.32f, 0), new Vector3(0.56f, 0.40f, 0.56f), iron);
            pot.name = "CookPot";
            Art.Cyl(g, new Vector3(0, 1.50f, 0), new Vector3(0.30f, 0.03f, 0.30f), Art.Mat(new Color(0.10f, 0.08f, 0.06f)));
            Art.Cyl(g, new Vector3(0.16f, 1.62f, 0.10f), new Vector3(0.025f, 0.26f, 0.025f), Art.Mat(Art.Wood), new Vector3(0, 0, 28));
            for (int i = 0; i < 4; i++) Art.Cube(g, new Vector3(-3f + i * 1.7f, 0.45f, 3.2f), new Vector3(1.0f, 0.9f, 1.0f), Art.Mat(Art.Wood));
            // The crates were dragged into a loose pile, not a parade: two more off the line, with sacks and a barrel.
            Armor.Mk(g, MeshKit.RoundedBox(new Vector3(0.9f, 0.8f, 0.9f), 0.05f, 3), Art.Mat(Art.Wood), new Vector3(3.1f, 0.4f, 2.55f), new Vector3(0, 24f, 0), 1f);
            Armor.Mk(g, MeshKit.RoundedBox(new Vector3(0.66f, 0.62f, 0.7f), 0.05f, 3), Art.Mat(Art.Wood), new Vector3(2.7f, 1.12f, 2.62f), new Vector3(0, -18f, 0), 1f);
            Art.Cyl(g, new Vector3(4.3f, 0.48f, 3.5f), new Vector3(0.52f, 0.48f, 0.52f), Art.Mat(Art.Wood));
            for (int i = 0; i < 2; i++) Art.Cyl(g, new Vector3(4.3f, 0.20f + i * 0.48f, 3.5f), new Vector3(0.545f, 0.035f, 0.545f), Art.Mat(Art.Bronze, 0.2f));
            for (int i = 0; i < 3; i++)
            {
                float a = i * 2.1f;
                Art.Ball(g, new Vector3(4.9f + Mathf.Cos(a) * 0.5f, 0.26f, 2.7f + Mathf.Sin(a) * 0.4f), new Vector3(0.44f, 0.5f, 0.36f), Art.Mat(new Color(0.62f, 0.55f, 0.38f), 0f, 0.2f));
            }
            // Bedrolls left in front of two tents, and a lean-to of hide and poles beside a third.
            for (int i = 0; i < 2; i++)
            {
                float a = i * 72f * Mathf.Deg2Rad + 0.3f;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                var bedPos = dir * 7.4f + new Vector3(dir.z, 0f, -dir.x) * (i == 0 ? 0.8f : -0.9f);
                Art.Cube(g, bedPos + Vector3.up * 0.12f, new Vector3(1.95f, 0.16f, 0.82f), Art.Mat(new Color(0.42f, 0.33f, 0.24f), 0f, 0.3f),
                    new Vector3(0, Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg + 90f, 0));
                Art.Cube(g, bedPos + Vector3.up * 0.22f + dir * 0.62f, new Vector3(0.52f, 0.18f, 0.72f), Art.Mat(new Color(0.74f, 0.67f, 0.50f)),
                    new Vector3(0, Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg + 90f, 0));
            }
            var lean = new GameObject("LeanTo").transform; lean.SetParent(g, false); lean.localPosition = new Vector3(-10.6f, 0f, -2.6f);
            lean.localRotation = Quaternion.Euler(0f, 76f, 0f);
            for (int i = 0; i < 3; i++) Art.Cyl(lean, new Vector3(-1.5f + i * 1.5f, 0.9f, -0.9f), new Vector3(0.09f, 0.9f, 0.09f), Art.Mat(Art.Wood));
            var hide = Art.Cube(lean, new Vector3(0f, 1.34f, 0.10f), new Vector3(3.6f, 0.06f, 2.3f), Art.Mat(new Color(0.48f, 0.36f, 0.26f)), new Vector3(-25f, 0f, 0f));
            hide.name = "HideRoof";
            Art.Cube(lean, new Vector3(0f, 1.02f, -0.92f), new Vector3(3.4f, 1.75f, 0.06f), Art.Mat(new Color(0.44f, 0.33f, 0.24f), 0f, 0.35f));
            for (int i = 0; i < 3; i++) Art.Cyl(lean, new Vector3(-1.5f + i * 1.5f, 0.45f, 1.1f), new Vector3(0.07f, 0.45f, 0.07f), Art.Mat(Art.Wood));
            Art.Cube(lean, new Vector3(-0.7f, 0.12f, 0.15f), new Vector3(1.85f, 0.16f, 0.78f), Art.Mat(new Color(0.42f, 0.33f, 0.24f), 0f, 0.3f));
            Art.Cube(lean, new Vector3(-1.5f, 0.24f, 0.15f), new Vector3(0.48f, 0.18f, 0.68f), Art.Mat(new Color(0.74f, 0.67f, 0.50f)));
            Armor.Mk(lean, MeshKit.RoundedBox(new Vector3(0.62f, 0.55f, 0.6f), 0.04f, 3), Art.Mat(Art.Wood), new Vector3(1.25f, 0.28f, 0.4f), new Vector3(0f, 18f, 0f), 1f);
            // House Ardhana banner, torn: the deserters still carry it.
            Art.Cyl(g, new Vector3(0, 3.0f, -5f), new Vector3(0.1f, 3.0f, 0.1f), Art.Mat(Art.Wood));
            Art.Cube(g, new Vector3(0.9f, 5.65f, -5f), new Vector3(2.0f, 0.12f, 0.12f), Art.Mat(Art.Bronze, 0.1f));
            Art.Cube(g, new Vector3(0.9f, 4.7f, -5f), new Vector3(1.8f, 2.0f, 0.05f), Art.Mat(Art.Bronze, 0.1f));
            Art.Cube(g, new Vector3(1.62f, 3.55f, -5f), new Vector3(0.34f, 0.55f, 0.04f), Art.Mat(Art.Bronze, 0.1f), new Vector3(0f, 0f, -8f));
        }

        /// Sarwana's survey station at the path mouth: the deserters' camp is a claim, not a raiding party, and
        /// the man who measures it works outside the tents. A stake, a sighting tube on a tripod and the ledger
        /// table mark the spot the quest sends you to, so the move out of the camp's centre reads as intended.
        static void SurveyStake(Transform root)
        {
            var g = new GameObject("SurveyStake").transform;
            g.SetParent(root, false);
            // Beside Sarwana, not on him: the surveyor's body stands at (-37,-23), so the station sits three
            // metres east with the sighting tube turned back toward the deserters' camp.
            g.localPosition = new Vector3(-33.5f, 0, -26.5f);
            var wood = Art.Mat(Art.Wood);
            var brass = Art.Metal(new Color(0.62f, 0.48f, 0.24f), 0.35f, 0.4f);
            // Claim stake with the House Ardhana survey seal burnt into the board.
            Art.Cyl(g, new Vector3(0, 0.95f, 0), new Vector3(0.08f, 0.95f, 0.08f), wood);
            Art.Cube(g, new Vector3(0, 1.78f, 0.02f), new Vector3(0.66f, 0.42f, 0.05f), Art.Mat(new Color(0.56f, 0.42f, 0.28f)), new Vector3(0f, -18f, 0f));
            Art.Cyl(g, new Vector3(0, 1.78f, 0.06f), new Vector3(0.13f, 0.02f, 0.13f), Art.Mat(new Color(0.30f, 0.18f, 0.10f)), new Vector3(90f, 0f, 0f));
            // Tripod and sighting tube, aimed back at the camp.
            for (int i = 0; i < 3; i++)
            {
                float a = i / 3f * Mathf.PI * 2f + 0.5f;
                var foot = new Vector3(Mathf.Cos(a) * 0.62f, 0.02f, Mathf.Sin(a) * 0.62f);
                var top = new Vector3(0f, 1.22f, 0f);
                var leg = Art.Cyl(g, (foot + top) * 0.5f + new Vector3(1.5f, 0f, 0.4f), new Vector3(0.035f, (top - foot).magnitude * 0.5f, 0.035f), wood);
                leg.transform.localRotation = Quaternion.FromToRotation(Vector3.up, (top - foot).normalized);
            }
            var tube = Art.Cyl(g, new Vector3(1.5f, 1.38f, 0.4f), new Vector3(0.07f, 0.46f, 0.07f), brass);
            tube.transform.localRotation = Quaternion.Euler(0f, -94f, 82f);
            Art.Ball(g, new Vector3(1.5f, 1.22f, 0.4f), new Vector3(0.12f, 0.12f, 0.12f), brass);
            // The ledger itself, open on a folding table beside the stake.
            Art.Cube(g, new Vector3(-1.25f, 0.74f, 0.2f), new Vector3(1.05f, 0.07f, 0.62f), wood, new Vector3(0f, 12f, 0f));
            for (int i = 0; i < 2; i++)
                Art.Cyl(g, new Vector3(-1.68f + i * 0.86f, 0.36f, 0.2f + (i == 0 ? -0.2f : 0.2f)), new Vector3(0.045f, 0.36f, 0.045f), wood);
            Art.Cube(g, new Vector3(-1.25f, 0.80f, 0.2f), new Vector3(0.72f, 0.05f, 0.46f), Art.Mat(new Color(0.88f, 0.82f, 0.68f)), new Vector3(0f, 12f, 0f));
            Art.Cube(g, new Vector3(-1.11f, 0.815f, 0.21f), new Vector3(0.5f, 0.01f, 0.34f), Art.Mat(new Color(0.13f, 0.11f, 0.10f)), new Vector3(0f, 12f, 0f));
            // A lamp on the stake, so the station is findable after the sun goes.
            Art.Ball(g, new Vector3(0.22f, 2.06f, 0f), new Vector3(0.11f, 0.13f, 0.11f), Art.Mat(new Color(1f, 0.78f, 0.42f), 2.2f));
            Art.PointLight(g, new Vector3(0.22f, 2.06f, 0f), new Color(1f, 0.78f, 0.45f), 9f, 1.1f);
        }

        static void ArchiveTent(Transform root)
        {
            var g = new GameObject("ArsipSarwa").transform;
            g.SetParent(root, false);
            g.localPosition = new Vector3(-22, 0, -18);
            Ruins.Tent(g, new Vector3(1.5f, 0, 1.5f), 3.6f, 3.8f, Art.Mat(new Color(0.78f, 0.70f, 0.52f)), Art.Mat(new Color(0.45f, 0.25f, 0.18f)), Art.Mat(Art.Wood), 200f);
            Art.Cube(g, new Vector3(-1.4f, 0.6f, 0), new Vector3(2.6f, 0.15f, 1.2f), Art.Mat(Art.Wood));
            Art.Cyl(g, new Vector3(-1.4f, 0.3f, -0.5f), new Vector3(0.12f, 0.3f, 0.12f), Art.Mat(Art.Wood));
            for (int i = 0; i < 2; i++)
                for (int k = 0; k < 2; k++)
                    Art.Cyl(g, new Vector3(-2.55f + i * 2.3f, 0.26f, -0.45f + k * 0.9f), new Vector3(0.09f, 0.26f, 0.09f), Art.Mat(Art.Wood));
            Art.Cyl(g, new Vector3(-2f, 0.78f, 0.1f), new Vector3(0.1f, 0.35f, 0.1f), Art.Mat(Art.Cloth), new Vector3(0, 0, 90)); // rolled records
            Art.Cyl(g, new Vector3(-1.2f, 0.78f, 0.2f), new Vector3(0.1f, 0.35f, 0.1f), Art.Mat(Art.Cloth), new Vector3(0, 0, 90));
            // The working archive: a scroll shelf, sealed record chests and a lamp to read by after dark.
            var shelf = new GameObject("RecordShelf").transform; shelf.SetParent(g, false); shelf.localPosition = new Vector3(-3.4f, 0f, 1.3f); shelf.localRotation = Quaternion.Euler(0f, 22f, 0f);
            for (int i = 0; i < 2; i++) Art.Cyl(shelf, new Vector3(-1.1f + i * 2.2f, 0.95f, 0f), new Vector3(0.10f, 0.95f, 0.10f), Art.Mat(Art.Wood));
            var shelfTop = Art.Cube(shelf, new Vector3(0f, 1.9f, 0f), new Vector3(2.5f, 0.10f, 0.62f), Art.Mat(Art.Wood));
            shelfTop.name = "ShelfTop";
            for (int i = 0; i < 2; i++)
            {
                Art.Cube(shelf, new Vector3(0f, 0.72f + i * 0.58f, 0f), new Vector3(2.3f, 0.07f, 0.54f), Art.Mat(Art.Wood));
                for (int r = 0; r < 6; r++)
                {
                    float x = -0.95f + r * 0.38f;
                    if (r == 3) continue;
                    Art.Cyl(shelf, new Vector3(x, 0.86f + i * 0.58f, 0f), new Vector3(0.12f, 0.13f, 0.12f),
                        Art.Mat(r % 2 == 0 ? Art.Cloth : new Color(0.80f, 0.72f, 0.54f), 0f, 0.1f), new Vector3(90f, 0f, 0f));
                }
            }
            Armor.Mk(shelf, MeshKit.RoundedBox(new Vector3(0.9f, 0.55f, 0.62f), 0.05f, 3), Art.Mat(Art.Wood), new Vector3(-0.4f, 0.28f, 0f), Vector3.zero, 1f);
            Armor.Mk(shelf, MeshKit.RoundedBox(new Vector3(0.86f, 0.10f, 0.58f), 0.03f), Art.Mat(Art.Bronze, 0.2f), new Vector3(-0.4f, 0.58f, 0f), Vector3.zero, 1f);
            for (int i = 0; i < 3; i++)
                Art.Cyl(g, new Vector3(-0.35f + i * 0.35f, 0.25f, -1.55f), new Vector3(0.16f, 0.25f, 0.16f), Art.Mat(new Color(0.55f, 0.32f, 0.20f), 0f, 0.25f));
            Ruins.LanternPost(g, new Vector3(-2.75f, 0f, -1.8f), 2.0f, 180f, Art.Mat(Art.Wood), Art.Mat(Art.Bronze, 0.2f),
                Art.Mat(new Color(1f, 0.78f, 0.42f), 2.0f));
        }

        static bool NearLandmark(float x, float z, float pad)
        {
            for (int i = 0; i < AvoidCentres.Length; i++)
                if ((new Vector2(x, z) - AvoidCentres[i]).magnitude < AvoidRadii[i] + pad) return true;
            return false;
        }

        static bool Avoids(float x, float z)
        {
            return !NearLandmark(x, z, 3f);
        }

        // ---------------------------------------------------------------- roadside

        static Material _rStone, _rDarkStone, _rWood, _rPaleWood, _rGilt, _rMoss, _rGlow;

        static readonly Vector2[] RoadEndsA =
        {
            new Vector2(0, 4), new Vector2(0, 0), new Vector2(0, 4),
            new Vector2(0, 0), new Vector2(-22, -18), new Vector2(-55, -28),
        };
        static readonly Vector2[] RoadEndsB =
        {
            new Vector2(60, 32), new Vector2(70, -52), new Vector2(-45, 52),
            new Vector2(-22, -18), new Vector2(-55, -28), new Vector2(-62, -66),
        };

        static Transform RoadChild(Transform parent, string name, Vector3 pos, float yaw)
        {
            var g = new GameObject(name).transform;
            g.SetParent(parent, false);
            g.localPosition = pos;
            g.localRotation = Quaternion.Euler(0f, yaw, 0f);
            return g;
        }

        static Vector2 RoadSide(Vector2 a, Vector2 b, float t, float offset)
        {
            var d = (b - a).normalized;
            return Vector2.Lerp(a, b, t) + new Vector2(-d.y, d.x) * offset;
        }

        /// Scatters readable small props along every road so the walk between landmarks is dressed,
        /// not just the landmarks themselves. Placement is deterministic and skips the flood plain.
        static void Roadside(Transform root)
        {
            _rStone = Art.Mat(new Color(0.58f, 0.55f, 0.47f), 0f, 0.22f);
            _rDarkStone = Art.Mat(new Color(0.34f, 0.32f, 0.29f), 0f, 0.18f);
            _rWood = Art.Mat(new Color(0.40f, 0.30f, 0.19f), 0f, 0.12f);
            _rPaleWood = Art.Mat(new Color(0.66f, 0.60f, 0.48f), 0f, 0.08f);
            _rGilt = Art.Metal(new Color(0.80f, 0.66f, 0.34f), 0.55f, 0.85f);
            _rMoss = Art.Mat(new Color(0.28f, 0.42f, 0.22f), 0f, 0.10f);
            _rGlow = Art.Mat(new Color(1f, 0.78f, 0.42f), 1.8f);

            var g = new GameObject("Roadside").transform;
            g.SetParent(root, false);
            var rng = new System.Random(1177);
            for (int s = 0; s < RoadEndsA.Length; s++)
            {
                const int N = 5;
                for (int i = 0; i < N; i++)
                {
                    float t = Mathf.Lerp(0.18f, 0.84f, (i + 0.5f) / N) + (float)(rng.NextDouble() - 0.5) * 0.04f;
                    float side = (i % 2 == 0 ? 1f : -1f) * (3.0f + (float)rng.NextDouble() * 1.6f);
                    var p = RoadSide(RoadEndsA[s], RoadEndsB[s], t, side);
                    float y = Ground.Y(p.x, p.y);
                    if (y < -0.4f) continue;                        // sea took this stretch
                    if (NearLandmark(p.x, p.y, 1.5f)) continue;     // leave landmark aprons clear
                    var pos = new Vector3(p.x, y, p.y);
                    float yaw = (float)rng.NextDouble() * 360f;
                    switch (rng.Next(7))
                    {
                        case 0: RoadMilestone(g, pos, yaw); break;
                        case 1: RoadCairn(g, pos, rng); break;
                        case 2: RoadDriftwood(g, pos, rng); break;
                        case 3: RoadFence(g, pos, yaw, rng); break;
                        case 4: RoadCart(g, pos, yaw); break;
                        case 5: RoadShrine(g, pos, yaw); break;
                        default: RoadCargo(g, pos, yaw, rng); break;
                    }
                }
            }
        }

        static void RoadMilestone(Transform parent, Vector3 pos, float yaw)
        {
            var g = RoadChild(parent, "RoadMilestone", pos, yaw);
            Art.Cube(g, new Vector3(0, 0.10f, 0), new Vector3(0.74f, 0.20f, 0.54f), _rStone);
            Art.Cube(g, new Vector3(0, 0.66f, 0), new Vector3(0.30f, 0.92f, 0.20f), _rStone, new Vector3(0, 0, 1.5f));
            Art.Cube(g, new Vector3(0, 1.15f, 0), new Vector3(0.36f, 0.10f, 0.24f), _rDarkStone);
            Art.Cube(g, new Vector3(0, 0.78f, 0.105f), new Vector3(0.20f, 0.30f, 0.02f), _rDarkStone);
            for (int i = 0; i < 3; i++)
                Art.Cube(g, new Vector3(0, 0.70f + i * 0.15f, 0.118f), new Vector3(0.12f, 0.022f, 0.012f), _rGilt);
            Art.Ball(g, new Vector3(0.28f, 0.06f, 0.20f), new Vector3(0.18f, 0.10f, 0.16f), _rMoss);
        }

        static void RoadCairn(Transform parent, Vector3 pos, System.Random rng)
        {
            var g = RoadChild(parent, "RoadCairn", pos, 0f);
            float y = 0f;
            for (int i = 0; i < 5; i++)
            {
                float r = 0.34f - i * 0.05f;
                var rock = Art.Ball(g,
                    new Vector3((float)(rng.NextDouble() - 0.5) * 0.18f, y + r * 0.45f, (float)(rng.NextDouble() - 0.5) * 0.18f),
                    new Vector3(r * 2f, r * 1.1f, r * 1.7f), _rStone);
                rock.transform.localRotation = Quaternion.Euler(
                    (float)rng.NextDouble() * 18f, (float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 18f);
                y += r * 0.9f;
            }
            Art.Ball(g, new Vector3(0.30f, 0.06f, 0.22f), new Vector3(0.22f, 0.08f, 0.20f), _rMoss);
        }

        static void RoadDriftwood(Transform parent, Vector3 pos, System.Random rng)
        {
            var g = RoadChild(parent, "RoadDriftwood", pos, 0f);
            for (int i = 0; i < 4; i++)
            {
                float len = 1.2f + (float)rng.NextDouble() * 1.3f;
                float r = 0.13f - i * 0.015f;
                Art.Cyl(g,
                    new Vector3((float)(rng.NextDouble() - 0.5) * 0.7f, 0.05f + i * 0.07f, (float)(rng.NextDouble() - 0.5) * 0.5f),
                    new Vector3(r, len * 0.5f, r), _rPaleWood,
                    new Vector3((float)rng.NextDouble() * 6f, (float)rng.NextDouble() * 360f, 86f + (float)rng.NextDouble() * 8f));
            }
            for (int i = 0; i < 2; i++)
                Art.Cyl(g, new Vector3(-0.3f + i * 0.55f, 0.22f, 0.30f), new Vector3(0.05f, 0.55f, 0.05f), _rWood,
                    new Vector3((float)rng.NextDouble() * 40f - 20f, (float)rng.NextDouble() * 360f, 60f + (float)rng.NextDouble() * 25f));
        }

        static void RoadFence(Transform parent, Vector3 pos, float yaw, System.Random rng)
        {
            var g = RoadChild(parent, "RoadFence", pos, yaw);
            for (int i = 0; i < 4; i++)
            {
                float h = 0.85f + (float)rng.NextDouble() * 0.35f;
                Art.Cyl(g, new Vector3(-1.5f + i * 1.0f, h * 0.5f, 0f), new Vector3(0.10f, h * 0.5f, 0.10f), _rWood,
                    new Vector3((float)rng.NextDouble() * 8f - 4f, 0f, (float)rng.NextDouble() * 10f - 5f));
            }
            for (int r = 0; r < 2; r++)
                Art.Cube(g, new Vector3(0f, 0.42f + r * 0.34f, 0.02f), new Vector3(3.2f, 0.07f, 0.05f), _rPaleWood,
                    new Vector3(0f, 0f, (float)rng.NextDouble() * 2f - 1f));
            Art.Ball(g, new Vector3(1.1f, 0.05f, 0.18f), new Vector3(0.30f, 0.10f, 0.24f), _rMoss);
        }

        static void RoadCart(Transform parent, Vector3 pos, float yaw)
        {
            var g = RoadChild(parent, "BrokenCart", pos, yaw);
            Art.Cube(g, new Vector3(0f, 0.74f, 0f), new Vector3(1.7f, 0.10f, 1.0f), _rWood);
            for (int s = -1; s <= 1; s += 2)
                Art.Cube(g, new Vector3(0f, 0.92f, s * 0.48f), new Vector3(1.7f, 0.26f, 0.05f), _rPaleWood,
                    new Vector3(0f, 0f, s * 1.5f));
            Art.Cyl(g, new Vector3(-0.10f, 0.62f, 0f), new Vector3(0.09f, 1.04f, 0.09f), _rWood, new Vector3(90f, 0f, 0f));
            // One wheel still on the axle, one fallen flat: the cart has been sitting here a while.
            Armor.Mk(g, MeshKit.Torus(0.44f, 0.055f, 22, 5), _rWood, new Vector3(0.55f, 0.46f, 0.58f), new Vector3(90f, 0f, 0f), 1f);
            for (int i = 0; i < 4; i++)
                Art.Cube(g, new Vector3(0.55f, 0.46f, 0.58f), new Vector3(0.86f, 0.05f, 0.05f), _rWood, new Vector3(0f, 0f, i * 45f));
            Art.Ball(g, new Vector3(0.55f, 0.46f, 0.58f), new Vector3(0.14f, 0.14f, 0.10f), _rDarkStone);
            Armor.Mk(g, MeshKit.Torus(0.44f, 0.055f, 22, 5), _rWood, new Vector3(-0.95f, 0.07f, 0.62f), new Vector3(10f, 20f, 0f), 1f);
            for (int s = -1; s <= 1; s += 2)
                Art.Cube(g, new Vector3(-1.15f, 0.66f, s * 0.30f), new Vector3(0.95f, 0.07f, 0.07f), _rPaleWood,
                    new Vector3(0f, 0f, 4f));
        }

        static void RoadShrine(Transform parent, Vector3 pos, float yaw)
        {
            var g = RoadChild(parent, "WaysideShrine", pos, yaw);
            Art.Cube(g, new Vector3(0f, 0.11f, 0f), new Vector3(0.94f, 0.22f, 0.80f), _rStone);
            Art.Cube(g, new Vector3(0f, 0.36f, 0f), new Vector3(0.70f, 0.28f, 0.58f), _rStone);
            Art.Cube(g, new Vector3(0f, 0.62f, 0f), new Vector3(0.44f, 0.26f, 0.36f), _rDarkStone);
            Art.Ball(g, new Vector3(0f, 0.55f, 0.16f), new Vector3(0.13f, 0.13f, 0.10f), _rGlow);
            Art.Pyramid(g, new Vector3(0f, 0.80f, 0f), 0.62f, 0.54f, 0.28f, _rDarkStone);
            Art.Ball(g, new Vector3(0f, 0.98f, 0f), new Vector3(0.10f, 0.10f, 0.10f), _rGilt);
            Art.Ball(g, new Vector3(0.38f, 0.05f, 0.30f), new Vector3(0.24f, 0.09f, 0.20f), _rMoss);
        }

        static void RoadCargo(Transform parent, Vector3 pos, float yaw, System.Random rng)
        {
            var g = RoadChild(parent, "RoadCargo", pos, yaw);
            Armor.Mk(g, MeshKit.RoundedBox(new Vector3(0.72f, 0.56f, 0.66f), 0.04f, 3), _rPaleWood,
                new Vector3(0f, 0.28f, 0f), new Vector3(0f, (float)rng.NextDouble() * 24f, 0f), 1f);
            Art.Cube(g, new Vector3(0f, 0.57f, 0f), new Vector3(0.74f, 0.06f, 0.68f), _rWood);
            Art.Cyl(g, new Vector3(0.62f, 0.34f, -0.12f), new Vector3(0.42f, 0.34f, 0.42f), _rWood);
            for (int i = 0; i < 2; i++)
                Armor.Mk(g, MeshKit.Torus(0.215f, 0.028f, 18, 4), _rDarkStone,
                    new Vector3(0.62f, 0.18f + i * 0.30f, -0.12f), new Vector3(0f, 0f, 0f), 1f);
            var sack = Art.Ball(g, new Vector3(-0.55f, 0.22f, 0.30f), new Vector3(0.46f, 0.42f, 0.40f), Art.Mat(new Color(0.74f, 0.66f, 0.50f), 0f, 0.1f));
            sack.transform.localRotation = Quaternion.Euler(12f, 30f, -8f);
            Armor.Mk(g, MeshKit.Torus(0.20f, 0.035f, 16, 4), _rPaleWood, new Vector3(-0.52f, 0.04f, -0.28f), new Vector3(90f, 0f, 0f), 0.8f);
        }

        static void Vegetation(Transform root)
        {
            var g = new GameObject("Vegetation").transform;
            g.SetParent(root, false);
            var rng = new System.Random(42);
            var trunk = Art.Mat(new Color(0.38f, 0.28f, 0.17f));
            var frond = Art.Mat(new Color(0.18f, 0.45f, 0.20f), 0f, 0.3f);
            var frond2 = Art.Mat(new Color(0.24f, 0.55f, 0.26f), 0f, 0.3f);
            var rock = Art.Mat(new Color(0.46f, 0.45f, 0.43f), 0f, 0.05f);
            int placed = 0;
            // The plant budget is generous now that every palm shares one set of meshes and far ones sleep:
            // before the cache each palm minted its own two dozen shapes, which capped the density.
            for (int tries = 0; tries < 2400 && placed < 260; tries++)
            {
                float x = (float)(rng.NextDouble() * 192 - 96), z = (float)(rng.NextDouble() * 192 - 96);
                if (!Avoids(x, z)) continue;
                placed++;
                double kind = rng.NextDouble();
                if (kind < 0.5)
                {
                    float h = 4.6f + (float)rng.NextDouble() * 3.2f;
                    Flora.Palm(g, new Vector3(x, Ground.Y(x, z), z), h, (float)(rng.NextDouble() * 360), (float)(rng.NextDouble() * 18 - 9));
                }
                else if (kind < 0.8)
                {
                    Flora.Mangrove(g, new Vector3(x, Ground.Y(x, z), z), (float)(rng.NextDouble() * 360));
                }
                else
                {
                    float s = 0.7f + (float)rng.NextDouble() * 1.4f;
                    Art.Ball(g, new Vector3(x, Ground.Y(x, z) + s * 0.3f, z), new Vector3(s * 1.5f, s * 0.9f, s * 1.2f), rock)
                        .AddComponent<FarCull>();
                }
            }
            // A worked garden near the hub: banana clumps in the ring between the roads and the plaza.
            var garden = new System.Random(9);
            for (int i = 0; i < 34; i++)
            {
                float a = (float)garden.NextDouble() * Mathf.PI * 2f;
                float r = 11f + (float)garden.NextDouble() * 22f;
                float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
                if (!Avoids(x, z)) continue;
                Flora.Banana(g, new Vector3(x, Ground.Y(x, z), z), (float)(garden.NextDouble() * 360),
                    0.55f + (float)garden.NextDouble() * 0.28f);
            }
            GroundCover(g);
        }

        /// Scattered grass tufts and pebble clusters close to the ground, so open ground is a place
        /// and not a painted plane. Every tuft shares one of two blade meshes and one of three cached
        /// materials, which keeps them in the dynamic batcher instead of one mesh each.
        static void GroundCover(Transform root)
        {
            var rng = new System.Random(77);
            float R(float a, float b) { return a + (float)rng.NextDouble() * (b - a); }
            var tufts = new[]
            {
                MeshKit.GrassTuft(14, 0.32f, 0.030f, 11),
                MeshKit.GrassTuft(18, 0.44f, 0.034f, 23),
                MeshKit.GrassTuft(11, 0.22f, 0.026f, 37)
            };
            var greens = new[]
            {
                Art.Mat(new Color(0.26f, 0.44f, 0.18f), 0f, 0.12f),
                Art.Mat(new Color(0.34f, 0.50f, 0.20f), 0f, 0.12f),
                Art.Mat(new Color(0.46f, 0.54f, 0.26f), 0f, 0.10f)
            };
            var dry = Art.Mat(new Color(0.56f, 0.51f, 0.29f), 0f, 0.08f);
            var gravel = Art.Mat(new Color(0.48f, 0.46f, 0.42f), 0f, 0.08f);
            var gravel2 = Art.Mat(new Color(0.60f, 0.56f, 0.50f), 0f, 0.06f);

            // Grass grows in patches, not a polka-dot field: a few hundred meadows, each a loose
            // scatter of tufts, and the painted ground decides which ones are green and which are dune grass.
            // Tufts are welded into one mesh per material per 25 m chunk, so the whole carpet is a few dozen
            // draw calls rather than a few thousand.
            var mats = new[] { greens[0], greens[1], greens[2], dry };
            var parts = new List<Mesh>[mats.Length * 16];
            var places = new List<Matrix4x4>[mats.Length * 16];
            for (int i = 0; i < parts.Length; i++) { parts[i] = new List<Mesh>(); places[i] = new List<Matrix4x4>(); }
            for (int meadow = 0; meadow < 300; meadow++)
            {
                float ma = R(0f, Mathf.PI * 2f), mr = Mathf.Sqrt(R(0f, 1f)) * 50f;
                float cx0 = Mathf.Cos(ma) * mr, cz0 = Mathf.Sin(ma) * mr;
                int count = 5 + rng.Next(11);
                for (int i = 0; i < count; i++)
                {
                    float a = R(0f, Mathf.PI * 2f), r = Mathf.Sqrt(R(0f, 1f)) * R(0.8f, 3.2f);
                    float x = cx0 + Mathf.Cos(a) * r, z = cz0 + Mathf.Sin(a) * r;
                    if (!Avoids(x, z)) continue;
                    float y = Ground.Y(x, z);
                    if (y < -0.8f) continue;               // marsh under the sea plane: no grass out of open water
                    var foot = TerrainBuilder.FootAt(x, z);
                    if (foot == Foot.Stone) continue;
                    // Worn roads are kept mostly clear: grass is a roadside weed there, not a carpet.
                    if (foot == Foot.Dirt && rng.NextDouble() < 0.8) continue;
                    bool dune = foot == Foot.Sand;
                    int mi = dune || rng.NextDouble() < 0.15 ? 3 : rng.Next(3);
                    float s = dune ? R(0.55f, 0.9f) : R(0.8f, 1.35f);
                    int chunk = Mathf.Clamp(Mathf.FloorToInt((x + 50f) / 25f), 0, 3) +
                                Mathf.Clamp(Mathf.FloorToInt((z + 50f) / 25f), 0, 3) * 4;
                    int slot = chunk * mats.Length + mi;
                    parts[slot].Add(tufts[rng.Next(tufts.Length)]);
                    places[slot].Add(Matrix4x4.TRS(new Vector3(x, y - 0.03f, z),
                        Quaternion.Euler(0f, R(0f, 360f), 0f), new Vector3(s, s * R(0.85f, 1.3f), s)));
                }
            }
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].Count == 0) continue;
                Armor.Mk(root, MeshKit.Merge("GrassChunk", parts[i], places[i]), mats[i % mats.Length], Vector3.zero);
            }

            // Pebble and shell drifts, heavier on the sand, so the eye reads grain at foot level.
            // Same trick as the grass: weld every stone into its chunk mesh.
            var stoneMats = new[] { gravel, gravel2 };
            var blobs = new List<Mesh>[stoneMats.Length * 16];
            var blobPlaces = new List<Matrix4x4>[stoneMats.Length * 16];
            for (int i = 0; i < blobs.Length; i++) { blobs[i] = new List<Mesh>(); blobPlaces[i] = new List<Matrix4x4>(); }
            var unit = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            var pebble = unit.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(unit);
            int drifts = 0;
            for (int tries = 0; tries < 1200 && drifts < 190; tries++)
            {
                float ang = R(0f, Mathf.PI * 2f), rad = Mathf.Sqrt(R(0f, 1f)) * 52f;
                float x = Mathf.Cos(ang) * rad, z = Mathf.Sin(ang) * rad;
                if (!Avoids(x, z)) continue;
                drifts++;
                float y = Ground.Y(x, z);
                if (y < -0.8f) continue;               // no pebble drifts on the sea floor
                int n = 2 + rng.Next(4);
                for (int i = 0; i < n; i++)
                {
                    float s = R(0.07f, 0.26f);
                    var px = x + R(-0.7f, 0.7f); var pz = z + R(-0.7f, 0.7f);
                    int chunk = Mathf.Clamp(Mathf.FloorToInt((px + 50f) / 25f), 0, 3) +
                                Mathf.Clamp(Mathf.FloorToInt((pz + 50f) / 25f), 0, 3) * 4;
                    int mi = rng.NextDouble() < 0.5 ? 0 : 1;
                    int slot = chunk * stoneMats.Length + mi;
                    blobs[slot].Add(pebble);
                    blobPlaces[slot].Add(Matrix4x4.TRS(
                        new Vector3(px, y + s * 0.28f, pz),
                        Quaternion.Euler(R(-12f, 12f), R(0f, 360f), R(-12f, 12f)),
                        new Vector3(s * R(1.0f, 1.5f), s * R(0.45f, 0.7f), s * R(1.0f, 1.4f))));
                }
            }
            for (int i = 0; i < blobs.Length; i++)
            {
                if (blobs[i].Count == 0) continue;
                Armor.Mk(root, MeshKit.Merge("PebbleChunk", blobs[i], blobPlaces[i]), stoneMats[i % stoneMats.Length], Vector3.zero);
            }
        }
    }
}
