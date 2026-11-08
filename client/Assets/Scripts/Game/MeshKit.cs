using System.Collections.Generic;
using UnityEngine;

namespace Lemurian
{
    /// Procedural meshes with smooth normals and metre-based UVs: surfaces of revolution (helmets, shields, skirts),
    /// rounded boxes (plates, vests), tapered capsules (limbs), extruded blades (keris, mandau, kujang),
    /// overlapping scale sheets (siping-siping), and torus rings. Every function returns a ready-to-use Mesh.
    public static class MeshKit
    {
        // ------------------------------------------------------------------ builder

        sealed class B
        {
            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<Vector3> N = new List<Vector3>();
            public readonly List<Vector2> UV = new List<Vector2>();
            public readonly List<int> T = new List<int>();

            public int Add(Vector3 p, Vector3 n, Vector2 uv) { V.Add(p); N.Add(n); UV.Add(uv); return V.Count - 1; }

            /// Adds a triangle, flipping the winding if it faces against the vertex normals (Unity: clockwise = front).
            public void Tri(int a, int b, int c)
            {
                var cross = Vector3.Cross(V[b] - V[a], V[c] - V[a]);
                var n = N[a] + N[b] + N[c];
                if (Vector3.Dot(cross, n) < 0f) { T.Add(a); T.Add(c); T.Add(b); } else { T.Add(a); T.Add(b); T.Add(c); }
            }

            public void Quad(int a, int b, int c, int d) { Tri(a, b, c); Tri(a, c, d); }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name };
                if (V.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                m.SetVertices(V); m.SetNormals(N); m.SetUVs(0, UV); m.SetTriangles(T, 0);
                m.RecalculateBounds();
                return m;
            }
        }

        /// A billowing square sail for the pinisi: width runs along Z, height along Y, and the belly billows along X.
        /// The head is narrower than the foot, so the silhouette is a gaff sail rather than a flat billboard.
        public static Mesh Sail(float foot, float head, float height, float belly, int seg = 10, int rows = 7, string name = "Sail")
        {
            var b = new B();
            var ids = new int[rows + 1, seg + 1];
            for (int r = 0; r <= rows; r++)
            {
                float v = r / (float)rows;
                float w = Mathf.Lerp(foot, head, Mathf.Pow(v, 0.85f));
                for (int c = 0; c <= seg; c++)
                {
                    float u = c / (float)seg;
                    float billow = Mathf.Sin(u * Mathf.PI) * Mathf.Sin(v * Mathf.PI) * belly;
                    ids[r, c] = b.Add(new Vector3(billow, v * height, (u - 0.5f) * w), Vector3.right, new Vector2(u, v * height));
                }
            }
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < seg; c++)
                    b.Quad(ids[r, c], ids[r, c + 1], ids[r + 1, c + 1], ids[r + 1, c]);
            // Cloth is double-sided: duplicate the sheet with reversed winding and flipped normals,
            // so the sail does not vanish when the ship is viewed from the lee side.
            int sheet = b.V.Count;
            for (int i = 0; i < sheet; i++) b.Add(b.V[i] - Vector3.right * 0.01f, -b.N[i], b.UV[i]);
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < seg; c++)
                    b.Quad(ids[r, c] + sheet, ids[r + 1, c] + sheet, ids[r + 1, c + 1] + sheet, ids[r, c + 1] + sheet);
            var m = b.ToMesh(name);
            m.RecalculateNormals();
            return m;
        }

        // ------------------------------------------------------------------ surface of revolution

        /// Revolve a profile (radius, height) around Y. Points go bottom to top. Normals follow the profile curve.
        public static Mesh Lathe(Vector2[] profile, int segments = 20, float tile = 1f, string name = "Lathe")
        {
            var b = new B();
            int n = profile.Length;
            var normal2 = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                var a = profile[Mathf.Max(0, i - 1)]; var c = profile[Mathf.Min(n - 1, i + 1)];
                var t = (c - a).normalized;
                normal2[i] = new Vector2(t.y, -t.x);
            }
            float len = 0f;
            var rows = new int[n][];
            for (int i = 0; i < n; i++)
            {
                if (i > 0) len += (profile[i] - profile[i - 1]).magnitude;
                rows[i] = new int[segments + 1];
                for (int s = 0; s <= segments; s++)
                {
                    float th = s / (float)segments * Mathf.PI * 2f, cs = Mathf.Cos(th), sn = Mathf.Sin(th);
                    var p = new Vector3(profile[i].x * cs, profile[i].y, profile[i].x * sn);
                    var nn = new Vector3(normal2[i].x * cs, normal2[i].y, normal2[i].x * sn).normalized;
                    rows[i][s] = b.Add(p, nn, new Vector2(s / (float)segments * Mathf.PI * 2f * Mathf.Max(0.05f, profile[i].x) / tile, len / tile));
                }
            }
            for (int i = 0; i < n - 1; i++)
                for (int s = 0; s < segments; s++)
                    b.Quad(rows[i][s], rows[i][s + 1], rows[i + 1][s + 1], rows[i + 1][s]);
            return b.ToMesh(name);
        }

        /// A half-sphere dome of radius r, optionally squashed. For helmets and caps.
        public static Mesh Dome(float r, float height, int segments = 20, int rings = 8, float cutBelow = 0f)
        {
            var pts = new List<Vector2>();
            for (int i = 0; i <= rings; i++)
            {
                float a = i / (float)rings * Mathf.PI * 0.5f;
                pts.Add(new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * height - cutBelow));
            }
            return Lathe(pts.ToArray(), segments, 1f, "Dome");
        }

        /// Splits every triangle into its own vertices and recomputes normals: a lathe built this way reads as cut
        /// facets instead of a smooth shell (boss crystals, rough stone).
        public static Mesh Facet(Mesh src)
        {
            var t = src.triangles; var v = src.vertices; var uv = src.uv;
            var m = new Mesh { name = src.name + "Facet" };
            if (t.Length > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            var nv = new Vector3[t.Length]; var nuv = new Vector2[t.Length]; var idx = new int[t.Length];
            for (int i = 0; i < t.Length; i++) { nv[i] = v[t[i]]; nuv[i] = uv[t[i]]; idx[i] = i; }
            m.vertices = nv; m.uv = nuv; m.triangles = idx;
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------------------------ rounded box

        /// A box with rounded edges and smooth normals; UVs in metres so textures tile naturally.
        public static Mesh RoundedBox(Vector3 size, float radius, int sub = 5, float tile = 1f)
        {
            var b = new B();
            var h = size * 0.5f;
            radius = Mathf.Min(radius, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.98f);
            Vector3[] axisN = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            Vector3[] axisU = { Vector3.forward, Vector3.back, Vector3.right, Vector3.right, Vector3.right, Vector3.left };
            Vector3[] axisV = { Vector3.up, Vector3.up, Vector3.forward, Vector3.back, Vector3.up, Vector3.up };
            for (int f = 0; f < 6; f++)
            {
                var ids = new int[sub + 1, sub + 1];
                for (int i = 0; i <= sub; i++)
                    for (int j = 0; j <= sub; j++)
                    {
                        float u = (i / (float)sub * 2f - 1f), v = (j / (float)sub * 2f - 1f);
                        var p = Vector3.Scale(axisN[f], h) + axisU[f] * (Mathf.Abs(Vector3.Dot(axisU[f], h)) * u) + axisV[f] * (Mathf.Abs(Vector3.Dot(axisV[f], h)) * v);
                        var inner = new Vector3(Mathf.Clamp(p.x, -(h.x - radius), h.x - radius), Mathf.Clamp(p.y, -(h.y - radius), h.y - radius), Mathf.Clamp(p.z, -(h.z - radius), h.z - radius));
                        var d = p - inner;
                        Vector3 nn = d.sqrMagnitude > 1e-8f ? d.normalized : axisN[f];
                        var pos = inner + nn * radius;
                        var uv = new Vector2(Vector3.Dot(pos, axisU[f]), Vector3.Dot(pos, axisV[f])) / tile;
                        ids[i, j] = b.Add(pos, nn, uv);
                    }
                for (int i = 0; i < sub; i++)
                    for (int j = 0; j < sub; j++)
                        b.Quad(ids[i, j], ids[i + 1, j], ids[i + 1, j + 1], ids[i, j + 1]);
            }
            return b.ToMesh("RoundedBox");
        }

        // ------------------------------------------------------------------ limbs

        /// A limb segment: round caps, radius `r0` at the top and `r1` at the bottom, `length` between cap centres. Hangs downward from y=0.
        public static Mesh TaperedCapsule(float r0, float r1, float length, int segments = 14, int capRings = 4)
        {
            var pts = new List<Vector2>();
            for (int i = 0; i <= capRings; i++)
            {
                float a = -Mathf.PI * 0.5f + i / (float)capRings * Mathf.PI * 0.5f; // bottom hemisphere, pole to equator
                pts.Add(new Vector2(Mathf.Cos(a) * r1, -length + Mathf.Sin(a) * r1));
            }
            for (int i = 0; i <= capRings; i++)
            {
                float a = i / (float)capRings * Mathf.PI * 0.5f; // top hemisphere, equator to pole
                pts.Add(new Vector2(Mathf.Cos(a) * r0, Mathf.Sin(a) * r0));
            }
            return Lathe(pts.ToArray(), segments, 1f, "Limb");
        }

        public static Mesh Torus(float R, float r, int seg = 24, int ring = 10)
        {
            var b = new B();
            var ids = new int[seg + 1, ring + 1];
            for (int i = 0; i <= seg; i++)
            {
                float th = i / (float)seg * Mathf.PI * 2f; var c = new Vector3(Mathf.Cos(th), 0, Mathf.Sin(th));
                for (int j = 0; j <= ring; j++)
                {
                    float ph = j / (float)ring * Mathf.PI * 2f;
                    var n = c * Mathf.Cos(ph) + Vector3.up * Mathf.Sin(ph);
                    ids[i, j] = b.Add(c * R + n * r, n, new Vector2(i / (float)seg * R * 6f, j / (float)ring * r * 6f));
                }
            }
            for (int i = 0; i < seg; i++)
                for (int j = 0; j < ring; j++)
                    b.Quad(ids[i, j], ids[i + 1, j], ids[i + 1, j + 1], ids[i, j + 1]);
            return b.ToMesh("Torus");
        }

        // ------------------------------------------------------------------ blades

        /// Extruded blade with a centre ridge (diamond section). Stations run along +Y: for each, left and right x and the y position.
        public static Mesh BladeStrip(float[] y, float[] xl, float[] xr, float thickness, string name = "Blade")
        {
            var b = new B();
            int n = y.Length;
            for (int i = 0; i < n - 1; i++)
            {
                float mx0 = (xl[i] + xr[i]) * 0.5f, mx1 = (xl[i + 1] + xr[i + 1]) * 0.5f;
                float t0 = thickness * 0.5f * Mathf.Clamp01(Mathf.Abs(xr[i] - xl[i]) * 8f), t1 = thickness * 0.5f * Mathf.Clamp01(Mathf.Abs(xr[i + 1] - xl[i + 1]) * 8f);
                for (int side = -1; side <= 1; side += 2)
                {
                    var l0 = new Vector3(xl[i], y[i], 0); var m0 = new Vector3(mx0, y[i], side * t0); var r0 = new Vector3(xr[i], y[i], 0);
                    var l1 = new Vector3(xl[i + 1], y[i + 1], 0); var m1 = new Vector3(mx1, y[i + 1], side * t1); var r1 = new Vector3(xr[i + 1], y[i + 1], 0);
                    Face(b, l0, m0, m1, l1, y[i]); // left bevel
                    Face(b, m0, r0, r1, m1, y[i]); // right bevel
                }
            }
            return b.ToMesh(name);
        }

        static void Face(B b, Vector3 a, Vector3 c, Vector3 d, Vector3 e, float v)
        {
            var n = Vector3.Cross(c - a, e - a).normalized;
            if (n.sqrMagnitude < 1e-6f) n = Vector3.Cross(d - a, e - a).normalized;
            int i0 = b.Add(a, n, new Vector2(a.x * 4f, a.y * 2f)), i1 = b.Add(c, n, new Vector2(c.x * 4f, c.y * 2f)), i2 = b.Add(d, n, new Vector2(d.x * 4f, d.y * 2f)), i3 = b.Add(e, n, new Vector2(e.x * 4f, e.y * 2f));
            b.Quad(i0, i1, i2, i3);
        }

        /// Keris: a straight or wavy (luk) blade with a widened base (ganja) and a pointed tip. `luk` = 0 for a straight keris.
        public static Mesh Keris(float length, int luk, float width = 0.06f)
        {
            int st = 32;
            var y = new float[st]; var xl = new float[st]; var xr = new float[st];
            for (int i = 0; i < st; i++)
            {
                float t = i / (float)(st - 1);
                y[i] = t * length;
                float w = width * (t < 0.12f ? 1.25f : 1f) * Mathf.Pow(1f - t, 0.75f) * (0.55f + 0.45f * (1f - t));
                float wave = luk > 0 ? Mathf.Sin(t * Mathf.PI * luk) * width * 0.9f * (t > 0.12f ? 1f : t / 0.12f) : 0f;
                xl[i] = wave - w; xr[i] = wave + w;
            }
            return BladeStrip(y, xl, xr, width * 0.55f, "Keris");
        }

        /// Single-edge curved blade (mandau, kujang-like): `curve` bends the blade, `belly` widens it toward the tip, `hook` adds the kujang notch.
        public static Mesh CurvedBlade(float length, float width, float curve, float belly, bool hook = false)
        {
            int st = 30;
            var y = new float[st]; var xl = new float[st]; var xr = new float[st];
            for (int i = 0; i < st; i++)
            {
                float t = i / (float)(st - 1);
                y[i] = t * length;
                float c = curve * t * t * length;
                float w = width * (0.55f + belly * Mathf.Sin(Mathf.Clamp01(t * 1.15f) * Mathf.PI * 0.85f)) * Mathf.Pow(1f - t, 0.4f);
                float back = width * 0.35f;
                float notch = hook && t > 0.55f && t < 0.7f ? -w * 0.45f : 0f;
                xl[i] = c - w + notch; xr[i] = c + back * (1f - t * 0.5f);
            }
            return BladeStrip(y, xl, xr, width * 0.5f, "CurvedBlade");
        }

        /// A pinnate palm frond: the blade widens into leaflet teeth along the rachis instead of
        /// staying one smooth card, so the silhouette is cut and the edge catches the light.
        /// Leaflet spacing is even in length; the widest teeth sit a third of the way out.
        public static Mesh PalmFrond(float length, float width, float curve, int leaflets)
        {
            int st = leaflets * 2 + 3;
            var y = new float[st]; var xl = new float[st]; var xr = new float[st];
            for (int i = 0; i < st; i++)
            {
                float t = i / (float)(st - 1);
                y[i] = t * length;
                float c = curve * t * t * length;
                // Long at the base, short toward the tip, and gone at the very end.
                float taper = Mathf.Sin(Mathf.Clamp01(t * 1.06f) * Mathf.PI * 0.94f) * Mathf.Pow(1f - t, 0.22f);
                float tooth = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(t * leaflets * Mathf.PI));
                float w = width * taper * tooth;
                xl[i] = c - w * (0.92f - t * 0.10f);
                xr[i] = c + w * (0.72f - t * 0.10f);
            }
            return BladeStrip(y, xl, xr, width * 0.10f, "PalmFrond");
        }

        /// Welds copies of `parts` (each placed by its matrix) into one mesh. Used for ground cover:
        /// thousands of tufts would be thousands of draw calls one by one, and a few chunk meshes are not.
        public static Mesh Merge(string name, System.Collections.Generic.List<Mesh> parts, System.Collections.Generic.List<Matrix4x4> places)
        {
            var b = new B();
            for (int p = 0; p < parts.Count; p++)
            {
                var m = parts[p];
                var mat = places[p];
                var v = m.vertices; var n = m.normals; var uv = m.uv; var tris = m.triangles;
                int first = b.V.Count;
                for (int i = 0; i < v.Length; i++)
                    b.Add(mat.MultiplyPoint3x4(v[i]), mat.MultiplyVector(n[i]).normalized, uv[i]);
                for (int i = 0; i < tris.Length; i++) b.T.Add(first + tris[i]);
            }
            return b.ToMesh(name);
        }

        /// A clump of grass blades welded into one mesh, so a tuft costs one renderer instead of one per blade.
        /// Each blade rises out of the clump centre and tips over along its own direction.
        public static Mesh GrassTuft(int blades, float height, float width, int seed)
        {
            var rng = new System.Random(seed);
            var b = new B();
            for (int i = 0; i < blades; i++)
            {
                float a = i / (float)blades * Mathf.PI * 2f + (float)rng.NextDouble() * 1.1f;
                float H = height * (0.55f + (float)rng.NextDouble() * 0.85f);
                float W = width * (0.7f + (float)rng.NextDouble() * 0.6f);
                float lean = 0.45f + (float)rng.NextDouble() * 0.85f;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                var side = new Vector3(-dir.z, 0f, dir.x);
                var root = dir * ((float)rng.NextDouble() * 0.16f);
                AppendBlade(b, root, dir, side, H, W, lean, 5);
            }
            return b.ToMesh("GrassTuft");
        }

        static void AppendBlade(B b, Vector3 origin, Vector3 dir, Vector3 side, float height, float width, float lean, int st)
        {
            var pts = new Vector3[st + 1];
            var wds = new float[st + 1];
            var p = origin;
            float ds = height / st;
            for (int s = 0; s <= st; s++)
            {
                float t = s / (float)st;
                float th = lean * t * t;            // the tip bends over more than the base
                pts[s] = p;
                wds[s] = width * Mathf.Sin(Mathf.Clamp01(0.25f + t * 0.9f) * Mathf.PI) * (1f - 0.25f * t);
                p += (Vector3.up * Mathf.Cos(th) + dir * Mathf.Sin(th)) * ds;
            }
            var n = Vector3.Cross(side, Vector3.up).normalized;
            if (n.sqrMagnitude < 1e-4f) n = dir;
            // Both faces share the two edge vertices, with opposite winding and normals.
            for (int side2 = -1; side2 <= 1; side2 += 2)
            {
                int prev = -1, prev2 = -1;
                for (int s = 0; s <= st; s++)
                {
                    float w = Mathf.Max(0.0015f, wds[s]);
                    var l = pts[s] - side * w;
                    var r = pts[s] + side * w;
                    var nn = n * side2 + Vector3.up * 0.15f;
                    int vl = b.Add(l, nn, new Vector2(0f, s / (float)st));
                    int vr = b.Add(r, nn, new Vector2(1f, s / (float)st));
                    if (s > 0) b.Quad(prev, prev2, vr, vl);
                    prev = vl; prev2 = vr;
                }
            }
        }

        /// A hanging banner: a rectangular sheet with a swallow-tail notch at the bottom edge, built
        /// double-sided so it reads from both sides of the plaza. Origin at the top hoist corner, hanging
        /// down -Y and out +X; `BannerWave` flexes the sheet each frame.
        public static Mesh Banner(float width, float height, int segX, int segY)
        {
            var b = new B();
            for (int pass = 0; pass < 2; pass++)
            {
                var ids = new int[segY + 1, segX + 1];
                var nrm = pass == 0 ? Vector3.forward : Vector3.back;
                float off = pass == 0 ? 0f : -0.008f;
                for (int r = 0; r <= segY; r++)
                {
                    float v = r / (float)segY;
                    for (int c = 0; c <= segX; c++)
                    {
                        float u = c / (float)segX;
                        // The tail lifts toward the middle of the fly edge: a shallow V, not a straight hem.
                        float tail = v > 0.55f ? Mathf.SmoothStep(0f, 1f, (v - 0.55f) / 0.45f) * height * 0.30f * Mathf.Sin(u * Mathf.PI) : 0f;
                        ids[r, c] = b.Add(new Vector3(u * width, -v * height + tail, off), nrm, new Vector2(u, v));
                    }
                }
                for (int r = 0; r < segY; r++)
                    for (int c = 0; c < segX; c++)
                        b.Quad(ids[r, c], ids[r + 1, c], ids[r + 1, c + 1], ids[r, c + 1]);
            }
            return b.ToMesh("Banner");
        }

        // ------------------------------------------------------------------ scale armor

        /// A jacket of overlapping scales around an elliptical torso: the siping-siping of Majapahit and Singasari warriors.
        public static Mesh ScaleSheet(float yBottom, float yTop, float rxBottom, float rzBottom, float rxTop, float rzTop, int columns, int rows, float tilt = 0.02f, float scaleHeight = 1.9f)
        {
            var b = new B();
            float dy = (yTop - yBottom) / rows;
            for (int r = 0; r < rows; r++)
            {
                float t = r / (float)Mathf.Max(1, rows - 1);
                float y = yBottom + r * dy;
                float rx = Mathf.Lerp(rxBottom, rxTop, t), rz = Mathf.Lerp(rzBottom, rzTop, t);
                float outward = r * 0.0015f;
                for (int c = 0; c < columns; c++)
                {
                    float th = (c + 0.5f * (r % 2)) / columns * Mathf.PI * 2f;
                    var cs = Mathf.Cos(th); var sn = Mathf.Sin(th);
                    var n = new Vector3(cs / rx, 0, sn / rz).normalized;
                    var tg = new Vector3(-sn * rx, 0, cs * rz).normalized;
                    var p = new Vector3(rx * cs, y, rz * sn) + n * outward;
                    float w = Mathf.PI * 2f * (rx + rz) * 0.5f / columns * 1.18f;
                    float h = dy * scaleHeight;
                    var grid = new int[3, 3];
                    for (int gu = 0; gu < 3; gu++)
                        for (int gv = 0; gv < 3; gv++)
                        {
                            float u = gu / 2f - 0.5f, v = gv / 2f; // v: 0 top edge, 1 pointed bottom
                            float taper = 1f - 0.55f * v * v;
                            var pos = p + tg * (u * w * taper) + Vector3.down * (v * h) + n * (v * tilt + (1f - 4f * u * u) * 0.006f);
                            var nrm = (n + Vector3.down * 0.25f * v + tg * u * 0.3f).normalized;
                            grid[gu, gv] = b.Add(pos, nrm, new Vector2(gu / 2f, 1f - v));
                        }
                    for (int gu = 0; gu < 2; gu++)
                        for (int gv = 0; gv < 2; gv++)
                            b.Quad(grid[gu, gv], grid[gu + 1, gv], grid[gu + 1, gv + 1], grid[gu, gv + 1]);
                }
            }
            return b.ToMesh("ScaleSheet");
        }

        /// A flared skirt of hanging panels (kilts, sarongs, bark skirts).
        public static Mesh Skirt(float rTop, float rBottom, float height, int segments = 22, float waveAmp = 0.012f, int waves = 11)
        {
            var pts = new List<Vector2>();
            for (int i = 0; i <= 6; i++)
            {
                float t = i / 6f;
                pts.Add(new Vector2(Mathf.Lerp(rTop, rBottom, t * t), -t * height));
            }
            pts.Reverse();
            var m = Lathe(pts.ToArray(), segments, 1f, "Skirt");
            // Ripple the hem so it reads as cloth, not a cone.
            var v = m.vertices;
            for (int i = 0; i < v.Length; i++)
            {
                float k = Mathf.Clamp01(-v[i].y / height);
                float th = Mathf.Atan2(v[i].z, v[i].x);
                float f = 1f + Mathf.Sin(th * waves) * waveAmp * k * 4f;
                v[i] = new Vector3(v[i].x * f, v[i].y, v[i].z * f);
            }
            m.vertices = v;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
