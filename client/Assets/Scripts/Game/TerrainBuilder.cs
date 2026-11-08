using UnityEngine;

namespace Lemurian
{
    /// Height lookup for placing things on the ground (the server is flat 2D; the client adds relief).
    /// Which surface a step lands on. The terrain paint decides: the loudest layer under the foot is what it sounds like.
    public enum Foot { Grass, Sand, Dirt, Stone, Ash }

    public static class Ground
    {
        public static Terrain T;
        public static float Y(float x, float z)
        {
            return T == null ? 0f : T.SampleHeight(new Vector3(x, 0f, z)) + T.transform.position.y;
        }
        /// The surface under (x, z) for footsteps, matching the painted terrain layers.
        public static Foot FootAt(float x, float z) { return TerrainBuilder.FootAt(x, z); }
    }

    /// Real rolling terrain with PBR ground textures. Hubs and roads are flattened so buildings stay level;
    /// the coast falls into the sea; Ash Peak climbs into a volcano to the north.
    public static class TerrainBuilder
    {
        const float Size = 300f, MaxH = 110f, BaseY = -10f;
        const int Res = 513, Alpha = 512;

        struct Plat { public float X, Z, R; public Plat(float x, float z, float r) { X = x; Z = z; R = r; } }
        static Plat[] _plats;
        static Vector4[] _paths; // x1, z1, x2, z2
        static bool _ash;

        static readonly Plat[] KemuningPlats =
        {
            new Plat(0, 0, 17), new Plat(60, 32, 18), new Plat(-45, 55, 19), new Plat(70, -55, 17),
            new Plat(-62, -68, 23), new Plat(-55, -28, 13), new Plat(-22, -18, 9),
        };
        static readonly Vector4[] KemuningPaths =
        {
            new Vector4(0, 4, 60, 32), new Vector4(0, 0, 70, -52), new Vector4(0, 4, -45, 52),
            new Vector4(0, 0, -22, -18), new Vector4(-22, -18, -55, -28), new Vector4(-55, -28, -62, -66),
        };
        static readonly Plat[] OutpostPlats = { new Plat(0, -4, 24), new Plat(8, 6, 16) };
        static readonly Vector4[] OutpostPaths = { new Vector4(0, -14, 0, 8), new Vector4(0, 2, 30, 2), new Vector4(0, 2, -30, 2) };
        static readonly Plat[] AshPlats =
        {
            new Plat(0, 0, 17), new Plat(-50, 50, 21), new Plat(55, 40, 18), new Plat(68, -58, 21), new Plat(-60, -68, 30),
        };
        static readonly Vector4[] AshPaths =
        {
            new Vector4(2, 3, -48, 46), new Vector4(2, 3, 52, 40), new Vector4(52, 40, 66, -54), new Vector4(2, 3, -58, -64),
        };

        static float Smooth(float a, float b, float v)
        {
            float t = Mathf.Clamp01((v - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        static float Fbm(float x, float z, int oct, float f, float seed)
        {
            float a = 1f, sum = 0f, norm = 0f;
            for (int i = 0; i < oct; i++)
            {
                sum += a * (Mathf.PerlinNoise(x * f + seed, z * f + seed) - 0.5f) * 2f;
                norm += a; a *= 0.5f; f *= 2f;
            }
            return sum / norm;
        }

        static float PathDist(float x, float z)
        {
            float best = 1e9f;
            for (int i = 0; i < _paths.Length; i++)
            {
                var p = _paths[i];
                float dx = p.z - p.x, dz = p.w - p.y;
                float len2 = dx * dx + dz * dz;
                float t = Mathf.Clamp01(((x - p.x) * dx + (z - p.y) * dz) / len2);
                float qx = p.x + dx * t - x, qz = p.y + dz * t - z;
                best = Mathf.Min(best, Mathf.Sqrt(qx * qx + qz * qz));
            }
            return best;
        }

        /// Ground height in meters above sea level for world (x, z).
        static float H(float x, float z)
        {
            float h = Fbm(x, z, 4, _ash ? 0.018f : 0.013f, 13f) * (_ash ? 5.5f : 3.1f) + Fbm(x, z, 2, 0.09f, 5f) * 0.3f;
            if (_ash)
            {
                float r = 1f - Mathf.Abs(Fbm(x, z, 3, 0.012f, 31f));
                h += r * r * 5.5f;
            }
            float w = 0f;
            for (int i = 0; i < _plats.Length; i++)
            {
                float d = Mathf.Sqrt((x - _plats[i].X) * (x - _plats[i].X) + (z - _plats[i].Z) * (z - _plats[i].Z));
                w = Mathf.Max(w, 1f - Smooth(_plats[i].R, _plats[i].R + 22f, d));
            }
            h = Mathf.Lerp(h, 0f, w);
            h = Mathf.Lerp(h, 0f, (1f - Smooth(2.5f, 9f, PathDist(x, z))) * 0.9f);
            float e = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));
            h = Mathf.Lerp(h, h * 0.2f - 0.35f, Smooth(86f, 99f, e));   // soften into a beach
            h = Mathf.Lerp(h, -9.5f, Smooth(99f, 126f, e));              // fall into the sea
            if (_ash)
            {
                float vn = 0.55f + 0.45f * (Fbm(x, z, 3, 0.02f, 9f) * 0.5f + 0.5f);
                float vz = Smooth(46f, 150f, z);
                h = Mathf.Max(h, vz * vz * 98f * vn);                    // the volcano to the north
                h = Mathf.Max(h, Smooth(96f, 150f, Mathf.Abs(x)) * 38f * (0.6f + 0.4f * (Fbm(x, z, 3, 0.02f, 21f) * 0.5f + 0.5f)) * Smooth(-60f, 20f, z));
            }
            return Mathf.Clamp(h, BaseY + 0.5f, BaseY + MaxH - 1f);
        }

        static Texture2D Tex(string id) { return Resources.Load<Texture2D>("Tex/" + id); }

        // ------------------------------------------------------------------ generated meadow

        static Texture2D _grassD, _grassN;

        static float TileNoise(float u, float v, int cells)
        {
            float f = 0f, amp = 0.5f, c = cells;
            for (int o = 0; o < 3; o++) { f += WaterKit.VNoise(u, v, (int)c) * amp; amp *= 0.5f; c *= 2f; }
            return Mathf.Clamp01(f / 0.875f);
        }

        /// The meadow cover is generated, not photographed. The aerial grass photo carries boulders and bare
        /// soil baked in, which at a five-metre tile read as green mould up close; a tileable field of soft
        /// colour patches crossed by fine blade streaks reads as grass at both arm's length and from a hill.
        static void BuildGrass()
        {
            if (_grassD != null) return;
            const int N = 512;
            _grassD = new Texture2D(N, N, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "GrassAlbedo" };
            _grassN = new Texture2D(N, N, TextureFormat.RGBA32, true, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "GrassNormal" };
            var d = new Color32[N * N]; var n = new Color32[N * N];
            var h = new float[N, N];
            var deep = new Color(0.17f, 0.26f, 0.12f);
            var lush = new Color(0.29f, 0.39f, 0.17f);
            var dry = new Color(0.46f, 0.43f, 0.24f);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = x / (float)N, v = y / (float)N;
                    float patch = TileNoise(u, v, 4);        // broad meadow patches
                    float fine = TileNoise(u, v, 16);
                    // Integer frequencies only, so the blade field wraps with the tile. Kept at ~15 cm stripes on a
                    // six-metre tile: at 160 cycles a blade fell below one texel and the mip chain averaged the whole
                    // field into white-green speckle, which is what made the meadow read as static.
                    float blade = 0.5f + 0.5f * Mathf.Sin((u * 38f + v * 15f) * Mathf.PI * 2f + patch * 9f + fine * 4f);
                    float dryK = Smooth(0.52f, 0.80f, patch * 0.7f + fine * 0.3f);
                    var c = Color.Lerp(Color.Lerp(deep, lush, patch), dry, dryK * 0.6f);
                    // Scuffs of bare earth and a few dry clumps break the carpet; without them a generated
                    // field tones down to a flat sage once ACES and the warm sun get hold of it.
                    float soilK = Smooth(0.70f, 0.88f, TileNoise(u, v, 7));
                    c = Color.Lerp(c, new Color(0.31f, 0.24f, 0.15f), soilK * 0.72f);
                    float shade = 0.92f + blade * 0.06f + fine * 0.06f;
                    d[y * N + x] = new Color(c.r * shade, c.g * shade, c.b * shade);
                    h[x, y] = patch * 0.45f + fine * 0.35f + blade * 0.2f;
                }
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = h[(x + 1) % N, y] - h[(x - 1 + N) % N, y];
                    float dy = h[x, (y + 1) % N] - h[x, (y - 1 + N) % N];
                    var nv = new Vector3(-dx * 2.4f, -dy * 2.4f, 1f).normalized;
                    n[y * N + x] = new Color32((byte)((nv.x * 0.5f + 0.5f) * 255), (byte)((nv.y * 0.5f + 0.5f) * 255), (byte)((nv.z * 0.5f + 0.5f) * 255), 255);
                }
            _grassD.SetPixels32(d); _grassD.Apply(true);
            _grassN.SetPixels32(n); _grassN.Apply(true);
        }

        static TerrainLayer GrassLayer(float tile)
        {
            BuildGrass();
            return new TerrainLayer
            {
                diffuseTexture = _grassD, normalMapTexture = _grassN, tileSize = new Vector2(tile, tile),
                smoothness = 0f, metallic = 0f, normalScale = 0.75f, diffuseRemapMax = new Vector4(0.96f, 0.99f, 0.92f, 1f)
            };
        }

        static TerrainLayer Layer(string id, float tile)
        {
            var l = new TerrainLayer { diffuseTexture = Tex(id + "_d"), normalMapTexture = Tex(id + "_n"), tileSize = new Vector2(tile, tile), smoothness = 0f, metallic = 0f, normalScale = 1.1f };
            if (_ash) l.diffuseRemapMax = new Vector4(0.42f, 0.37f, 0.35f, 1f); // volcanic ground reads dark and warm
            else l.diffuseRemapMax = id.StartsWith("coast_sand") ? new Vector4(0.50f, 0.45f, 0.35f, 1f) : new Vector4(0.62f, 0.62f, 0.55f, 1f);
            return l;
        }

        /// The four terrain-layer weights at a point, shaped exactly as the splatmap is painted. Layer 0 is the
        /// default cover (grass, or grey ash on the volcano), 1 sand, 2 dirt, 3 rock.
        static void Splat(float x, float z, out float w0, out float w1, out float w2, out float w3)
        {
            float h = H(x, z);
            float sx = H(x + 1.2f, z) - H(x - 1.2f, z), sz = H(x, z + 1.2f) - H(x, z - 1.2f);
            float slope = Mathf.Sqrt(sx * sx + sz * sz) / 2.4f; // rise over run
            float pd = PathDist(x, z);
            float noise = Fbm(x, z, 3, 0.05f, 3f) * 0.5f + 0.5f;
            if (_ash)
            {
                float rock = Mathf.Clamp01(Smooth(0.35f, 0.8f, slope) + Smooth(14f, 30f, h) * 0.8f);
                float cinder = Smooth(0.52f, 0.72f, noise) * 0.85f + Smooth(30f, 70f, h) * 0.5f;
                float dirt = 1f - Smooth(1.6f, 3.2f, pd);
                for (int p = 0; p < _plats.Length; p++)
                {
                    float d = Mathf.Sqrt((x - _plats[p].X) * (x - _plats[p].X) + (z - _plats[p].Z) * (z - _plats[p].Z));
                    if (p != 4) dirt = Mathf.Max(dirt, (1f - Smooth(_plats[p].R * 0.35f, _plats[p].R * 0.6f, d)) * 0.7f); // worn hub ground
                }
                w3 = dirt; w1 = rock * (1f - dirt); w2 = cinder * (1f - dirt) * (1f - rock); w0 = Mathf.Max(0.05f, 1f - w1 - w2 - w3);
            }
            else
            {
                float coastNear = Smooth(78f, 96f, Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)));
                float sand = (1f - Smooth(-0.75f, -0.15f, h)) * coastNear; // sand only on the real beach near the shore
                float rock = Smooth(0.38f, 0.85f, slope);
                float dirt = 1f - Smooth(1.5f, 3.0f, pd);
                for (int p = 0; p < _plats.Length; p++)
                {
                    float d = Mathf.Sqrt((x - _plats[p].X) * (x - _plats[p].X) + (z - _plats[p].Z) * (z - _plats[p].Z));
                    dirt = Mathf.Max(dirt, (1f - Smooth(_plats[p].R * 0.3f, _plats[p].R * 0.55f, d)) * 0.55f);
                }
                w2 = dirt * (1f - sand); w3 = rock * (1f - sand) * (1f - dirt); w1 = Mathf.Clamp01(sand); w0 = Mathf.Max(0.05f, 1f - w1 - w2 - w3);
            }
            float sum = w0 + w1 + w2 + w3;
            w0 /= sum; w1 /= sum; w2 /= sum; w3 /= sum;
        }

        /// Footstep surface: the strongest painted layer wins. On the volcano the same slots mean grey ground,
        /// rocky ground, burned cinder and worn gravel, which read as stone, stone, ash and gravel.
        public static Foot FootAt(float x, float z)
        {
            if (_plats == null) return Foot.Grass;
            // The hubs are paved with stone tiles laid over the ground: right on the platform, the boot rings on stone
            // whatever the terrain paint says underneath.
            for (int p = 0; p < _plats.Length; p++)
            {
                float dx = x - _plats[p].X, dz = z - _plats[p].Z;
                if (dx * dx + dz * dz < _plats[p].R * _plats[p].R * 0.2f) return Foot.Stone;
            }
            // The beach: the pale sand runs from the dune line down to the water, wider than the painted sand layer,
            // which only covers the wet strip.
            if (!_ash && Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) > 88f && H(x, z) < 2.5f) return Foot.Sand;
            Splat(x, z, out float w0, out float w1, out float w2, out float w3);
            float m = Mathf.Max(Mathf.Max(w0, w1), Mathf.Max(w2, w3));
            if (_ash)
            {
                if (m == w2) return Foot.Ash;                      // burned cinder: soft, crunchy
                if (m == w3) return Foot.Dirt;                     // worn gravel around the hubs
                return Foot.Stone;
            }
            if (m == w1) return Foot.Sand;
            if (m == w2) return Foot.Dirt;
            if (m == w3) return Foot.Stone;
            return Foot.Grass;
        }

        // ------------------------------------------------------------------ terrain detail

        /// Meadow grass scattered by the terrain itself. The welded tuft carpet in WorldBuilder only reaches
        /// 50 m out from the plaza; past that the ground was a painted plane. Detail meshes cost nothing outside
        /// the terrain's detail distance, so this covers the whole map and the hand-leaded clumps stay for the
        /// hero ground where the player actually stands still.
        static void BuildDetail(TerrainData td, float[,] grassW, float[,] hm)
        {
            if (_ash) return;                       // volcano ground: cinder, no meadow
            const int N = 512;
            td.SetDetailResolution(N, 16);          // 16-cell patches: the engine culls patches, not cells

            var mats = new[]
            {
                Art.Mat(new Color(0.33f, 0.50f, 0.22f), 0f, 0.12f),
                Art.Mat(new Color(0.40f, 0.55f, 0.25f), 0f, 0.12f),
                Art.Mat(new Color(0.52f, 0.58f, 0.30f), 0f, 0.10f),
                Art.Mat(new Color(0.62f, 0.56f, 0.36f), 0f, 0.08f)   // dune / dry grass
            };
            var meshes = new[]
            {
                MeshKit.GrassTuft(9, 0.34f, 0.030f, 11),
                MeshKit.GrassTuft(12, 0.46f, 0.034f, 23),
                MeshKit.GrassTuft(7, 0.26f, 0.026f, 37),
                MeshKit.GrassTuft(8, 0.30f, 0.026f, 51)
            };
            var protos = new DetailPrototype[mats.Length];
            for (int i = 0; i < protos.Length; i++)
            {
                // A prototype GameObject must not render itself; Unity reads its mesh and material.
                var go = new GameObject("GrassDetail" + i) { hideFlags = HideFlags.DontSave };
                go.AddComponent<MeshFilter>().sharedMesh = meshes[i];
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mats[i]; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                go.SetActive(false);
                protos[i] = new DetailPrototype
                {
                    prototype = go, usePrototypeMesh = true, renderMode = DetailRenderMode.VertexLit,
                    minWidth = 0.80f, maxWidth = 1.15f, minHeight = 0.75f, maxHeight = 1.10f,
                    noiseSpread = 0.4f, healthyColor = Color.white, dryColor = Color.white,
                    density = 1f, useInstancing = true, alignToGround = 0f, positionJitter = 0.55f
                };
            }
            td.detailPrototypes = protos;

            var maps = new int[mats.Length][,];
            for (int p = 0; p < maps.Length; p++) maps[p] = new int[N, N];
            var rng = new System.Random(5);
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    float w0 = grassW[j, i];
                    if (w0 < 0.4f) continue;
                    // The marsh inside the coast sits below the sea plane; grass planted there would stand up
                    // out of open water. Keep the detail layer on dry ground only.
                    if (hm[j, i] * MaxH + BaseY < -0.8f) continue;
                    float x = -Size / 2f + (i + 0.5f) * Size / N, z = -Size / 2f + (j + 0.5f) * Size / N;
                    // Clump map: grass grows in patches and thins into dry ground, never a uniform carpet.
                    float patch = Fbm(x, z, 2, 0.055f, 71f) * 0.5f + 0.5f;
                    // The hero ground already carries the hand-placed carpet out to 50 m; thin this layer there
                    // so the two scatters overlap into cover instead of doubling into fuzz.
                    float near = 1f - Smooth(38f, 68f, Mathf.Sqrt(x * x + z * z)) * 0.7f;
                    float p = w0 * (0.14f + 0.34f * patch) * near;
                    if (rng.NextDouble() >= p) continue;
                    bool dune = grassW[j, i] < 0.7f && rng.NextDouble() < 0.3;
                    int v = dune ? 3 : rng.Next(3);
                    maps[v][j, i]++;
                }
            for (int p = 0; p < maps.Length; p++) td.SetDetailLayer(0, 0, p, maps[p]);
        }

        public static Terrain Build(bool ash, bool outpost = false)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            _ash = ash;
            _plats = outpost ? OutpostPlats : ash ? AshPlats : KemuningPlats;
            _paths = outpost ? OutpostPaths : ash ? AshPaths : KemuningPaths;

            var td = new TerrainData { heightmapResolution = Res, alphamapResolution = Alpha };
            td.size = new Vector3(Size, MaxH, Size);
            var hm = new float[Res, Res];
            for (int j = 0; j < Res; j++)
                for (int i = 0; i < Res; i++)
                {
                    float x = -Size / 2f + i * Size / (Res - 1), z = -Size / 2f + j * Size / (Res - 1);
                    hm[j, i] = (H(x, z) - BaseY) / MaxH;
                }
            td.SetHeights(0, 0, hm);

            td.terrainLayers = ash
                ? new[] { Layer("ground_grey", 12f), Layer("rocky_terrain_02", 14f), Layer("burned_ground_01", 10f), Layer("dry_ground_rocks", 8f) }
                : new[] { GrassLayer(6f), Layer("coast_sand_rocks_02", 8f), Layer("dry_ground_rocks", 7f), Layer("gray_rocks", 12f) };

            var a = new float[Alpha, Alpha, 4];
            var grassW = new float[Alpha, Alpha];
            for (int j = 0; j < Alpha; j++)
                for (int i = 0; i < Alpha; i++)
                {
                    float x = -Size / 2f + (i + 0.5f) * Size / Alpha, z = -Size / 2f + (j + 0.5f) * Size / Alpha;
                    Splat(x, z, out float w0, out float w1, out float w2, out float w3);
                    a[j, i, 0] = w0; a[j, i, 1] = w1; a[j, i, 2] = w2; a[j, i, 3] = w3;
                    grassW[j, i] = w0;
                }
            td.SetAlphamaps(0, 0, a);
            BuildDetail(td, grassW, hm);

            var go = Terrain.CreateTerrainGameObject(td);
            go.name = ash ? "AshPeakTerrain" : "KemuningTerrain";
            go.transform.position = new Vector3(-Size / 2f, BaseY, -Size / 2f);
            var t = go.GetComponent<Terrain>();
            // The pipeline asset we create from script has no default terrain material, so give the terrain one explicitly.
            var sh = Shader.Find("Universal Render Pipeline/Terrain/Lit");
            if (sh != null) t.materialTemplate = new Material(sh);
            else Debug.LogWarning("TERRAIN shader not found");
            t.heightmapPixelError = 4f;
            t.basemapDistance = 220f;
            t.detailObjectDistance = 55f;          // grass is a foreground cue; past this it is only texture
            t.detailObjectDensity = 1f;
            t.drawInstanced = false;
            t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var col = go.GetComponent<TerrainCollider>();
            if (col != null) Object.Destroy(col);
            Ground.T = t;
            Debug.Log("TERRAIN built in " + sw.ElapsedMilliseconds + " ms");
            return t;
        }
    }
}
