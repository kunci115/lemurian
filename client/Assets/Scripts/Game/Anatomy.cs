using System.Collections.Generic;
using UnityEngine;

namespace Lemurian
{
    /// Muscles sculpted into the VRoid body itself, so a bare character reads as a body and not a smooth stick.
    /// The bind pose is T-posed and normalised (every bone has no rotation), so each mass is placed in model space from a
    /// humanoid bone origin: chest, spine, shoulders, arms, hips, legs. Vertices are pushed along their own normals by a
    /// compact bell field, and normals are re-aimed by the field's tangent gradient so the relief catches the light.
    /// Masses are broad and overlapping on purpose: a muscular body is one continuous form, not a row of bumps, and the
    /// bind pose has straight arms, so the biceps is a smooth front fullness and never the peak of a bent elbow.
    /// Cloth shells are cut from the body afterwards, so clothing follows the same muscles (owner: naked muscle striation).
    public static class Anatomy
    {
        static readonly bool Off = System.Environment.GetEnvironmentVariable("LEMURIAN_NOANATOMY") != null;

        struct Blob
        {
            public Vector3 C, R;   // centre and ellipsoid radii, model units
            public float A;        // displacement along the vertex normal, metres (negative carves a crease)
        }

        /// Writes the sculpted body into every body mesh on the model. Runs before Physique, so the heroic build scales the
        /// relief together with the limb it sits on. Body meshes are recognised by name, keeping face, hair and eyes untouched.
        public static void Apply(GlbModel m, bool female = false)
        {
            if (Off || m == null || m.Root == null) return;
            var nameOf = new Dictionary<Transform, string>();
            foreach (var kv in m.Bones) if (kv.Value != null) nameOf[kv.Value] = kv.Key;
            foreach (var smr in m.Root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = smr.sharedMesh;
                if (mesh == null || mesh.bindposes == null || mesh.bindposes.Length == 0 || mesh.boneWeights == null) continue;
                if (!BodyMesh(smr, mesh)) continue;
                var bones = smr.bones; var bp = mesh.bindposes;
                var origin = new Dictionary<string, Vector3>();
                int nb = Mathf.Min(bones.Length, bp.Length);
                for (int b = 0; b < nb; b++)
                {
                    var t = bones[b]; if (t == null) continue;
                    string bn; if (!nameOf.TryGetValue(t, out bn) || origin.ContainsKey(bn)) continue;
                    origin[bn] = bp[b].inverse.GetColumn(3);
                }
                var blobs = Blobs(origin, female);
                // The head skin lives on the Body mesh; the Face mesh is lashes, eyes and the mouth interior. Nose and lips
                // therefore go into the body's blob list, anchored on the head bone.
                { var fb = FaceBlobs(origin, female); if (fb.Count > 0) blobs.AddRange(fb); }
                if (System.Environment.GetEnvironmentVariable("LEMURIAN_FACEDBG") != null)
                {
                    Vector3 ho; origin.TryGetValue("head", out ho);
                    var bv = mesh.vertices;
                    Debug.Log("BODYDBG head=" + ho.ToString("F4") + " bounds=" + mesh.bounds.min.ToString("F4") + ".." + mesh.bounds.max.ToString("F4"));
                    for (float y0 = 1.50f; y0 < 1.74f; y0 += 0.02f)
                    {
                        float zmin = 9f, zmax = -9f; int cn = 0;
                        foreach (var q in bv) if (Mathf.Abs(q.x) < 0.02f && q.y >= y0 && q.y < y0 + 0.02f) { zmin = Mathf.Min(zmin, q.z); zmax = Mathf.Max(zmax, q.z); cn++; }
                        if (cn > 0) Debug.Log("BODYBAND y=" + y0.ToString("F2") + " n=" + cn + " zmin=" + zmin.ToString("F4") + " zmax=" + zmax.ToString("F4"));
                    }
                }
                if (blobs.Count == 0) continue;

                var v = mesh.vertices; var n = mesh.normals; var w = mesh.boneWeights;
                if (w == null || w.Length != v.Length) continue;
                bool hasN = n != null && n.Length == v.Length;
                const float e = 0.01f;
                for (int i = 0; i < v.Length; i++)
                {
                    var p = v[i]; var dir = hasN ? n[i] : Vector3.up;
                    if (dir.sqrMagnitude < 1e-6f) dir = Vector3.up;
                    float d = Relief(blobs, p);
                    if (Mathf.Abs(d) < 1e-5f) continue;
                    v[i] = p + dir * d;
                    if (!hasN) continue;
                    // Tangent slope of the field: a mass's far side tilts away from the light, its near side toward it.
                    var g = new Vector3(
                        Relief(blobs, p + Vector3.right * e) - Relief(blobs, p - Vector3.right * e),
                        Relief(blobs, p + Vector3.up * e) - Relief(blobs, p - Vector3.up * e),
                        Relief(blobs, p + Vector3.forward * e) - Relief(blobs, p - Vector3.forward * e)) / (2f * e);
                    g -= dir * Vector3.Dot(g, dir);
                    var nn = (dir - g * 3.0f).normalized;   // a little sharper than the true slope: the relief has to read at game distance
                    if (nn.sqrMagnitude > 0.5f) n[i] = nn;
                }
                var copy = Object.Instantiate(mesh);
                copy.name = mesh.name + "_anat";
                copy.vertices = v; if (hasN) copy.normals = n;
                copy.RecalculateBounds();
                smr.sharedMesh = copy;
            }
        }

        static bool BodyMesh(SkinnedMeshRenderer smr, Mesh mesh)
        {
            string n = (mesh.name ?? "") + "|" + smr.name;
            return n.Contains("Body") && !n.Contains("Face") && !n.Contains("Hair");
        }

        /// Sum of every muscle field at a point. Negative creases carry the separations between masses.
        static float Relief(List<Blob> b, Vector3 p)
        {
            float d = 0f;
            for (int i = 0; i < b.Count; i++)
            {
                var c = b[i];
                float x = (p.x - c.C.x) / c.R.x, y = (p.y - c.C.y) / c.R.y, z = (p.z - c.C.z) / c.R.z;
                float q = x * x + y * y + z * z;
                if (q >= 1f) continue;
                float s = 1f - q;
                d += c.A * s * s;   // compact bell: zero slope at the rim, so masses blend instead of stepping
            }
            return d;
        }

        static bool FaceMesh(SkinnedMeshRenderer smr, Mesh mesh)
        {
            string n = (mesh.name ?? "") + "|" + smr.name;
            return n.Contains("Face") && !n.Contains("Hair");
        }

        /// The VRM face plate is flat: VRoid paints the nose and lips instead of modelling them, so at three-quarters
        /// the profile is a mask. These blobs give the face a short nose bridge and tip, nostril wings, a philtrum
        /// and a pair of lips, all sized in millimetres around the head bone so they sit on the painted features.
        static List<Blob> FaceBlobs(Dictionary<string, Vector3> o, bool female)
        {
            var list = new List<Blob>();
            Vector3 h; if (!o.TryGetValue("head", out h)) return list;
            float s = female ? 0.86f : 1f;
            void F(Vector3 c, Vector3 r, float a) { list.Add(new Blob { C = h + c, R = r, A = a * s }); }
            // Measured on the body mesh: the head bone sits at y 1.534, z 0.027, and the face surface stands at
            // z 0.10..0.14 (head-relative +0.08..+0.11) between y 1.55 and 1.63. Blobs sit on that surface.
            F(new Vector3(0f, 0.082f, 0.082f), new Vector3(0.010f, 0.026f, 0.016f), 0.0050f);   // bridge
            F(new Vector3(0f, 0.058f, 0.088f), new Vector3(0.014f, 0.013f, 0.020f), 0.0100f);   // tip
            F(new Vector3(0.012f, 0.052f, 0.080f), new Vector3(0.008f, 0.008f, 0.014f), 0.0035f); // ala
            F(new Vector3(-0.012f, 0.052f, 0.080f), new Vector3(0.008f, 0.008f, 0.014f), 0.0035f);
            F(new Vector3(0f, 0.042f, 0.085f), new Vector3(0.016f, 0.004f, 0.012f), -0.0018f);  // under the nose
            F(new Vector3(0f, 0.034f, 0.086f), new Vector3(0.004f, 0.010f, 0.010f), -0.0012f);  // philtrum
            F(new Vector3(0f, 0.022f, 0.086f), new Vector3(0.022f, 0.006f, 0.014f), 0.0020f);   // upper lip
            F(new Vector3(0f, 0.016f, 0.088f), new Vector3(0.022f, 0.0025f, 0.012f), -0.0020f); // mouth line
            F(new Vector3(0f, 0.008f, 0.086f), new Vector3(0.018f, 0.006f, 0.013f), 0.0020f);   // lower lip
            F(new Vector3(0f, -0.006f, 0.080f), new Vector3(0.016f, 0.010f, 0.014f), 0.0020f);  // chin
            return list;
        }

        static List<Blob> Blobs(Dictionary<string, Vector3> o, bool female)
        {
            var list = new List<Blob>();
            Vector3 B(string name, Vector3 fallback) { Vector3 p; return o.TryGetValue(name, out p) ? p : fallback; }
            var hips = B("hips", new Vector3(0, 0.99f, 0));
            var spine = B("spine", new Vector3(0, 1.05f, 0));
            var chest = B("chest", new Vector3(0, 1.18f, 0));
            var upper = B("upperChest", new Vector3(0, 1.30f, 0));
            var neck = B("neck", new Vector3(0, 1.44f, 0));
            if (!o.ContainsKey("chest") && !o.ContainsKey("upperChest")) return list;

            float k = female ? 0.5f : 1f;         // women keep an athletic, not a bodybuilder, relief
            float kt = female ? 0.3f : 1f;        // chest masses are flatter on the athletic female build
            const float Gain = 3.0f;              // relief is read at ten metres, so the sculpt is deeper than anatomy books
            void Add(Vector3 c, Vector3 r, float a, int side = 0)
            {
                if (side != 0) c.x = Mathf.Abs(c.x) * side;
                list.Add(new Blob { C = c, R = r, A = a * Gain });
            }
            void Pair(Vector3 c, Vector3 r, float a) { Add(c, r, a, 1); Add(c, r, a, -1); }

            // ---- trunk: one broad chest mass, one abdominal sheet, then the flanks that tie them together
            Pair(chest + new Vector3(0.056f, 0.040f, 0.068f), new Vector3(0.108f, 0.058f, 0.040f), 0.0085f * kt);  // pectorals
            Pair(chest + new Vector3(0.060f, 0.002f, 0.078f), new Vector3(0.095f, 0.010f, 0.032f), -0.0045f * kt); // crease under the pec
            Add(chest + new Vector3(0f, 0.044f, 0.090f), new Vector3(0.018f, 0.060f, 0.028f), -0.0025f * k);        // sternum
            for (int row = 0; row < 3; row++)
            {
                Pair(spine + new Vector3(0.038f, -0.002f - row * 0.048f, 0.082f), new Vector3(0.040f, 0.024f, 0.046f), 0.0062f * k); // abs
                if (row > 0) Add(spine + new Vector3(0f, -0.002f - row * 0.048f + 0.024f, 0.088f), new Vector3(0.052f, 0.006f, 0.028f), -0.0028f * k); // groove between rows
            }
            Add(spine + new Vector3(0f, -0.052f, 0.088f), new Vector3(0.010f, 0.090f, 0.028f), -0.0028f * k);          // linea alba
            Pair(spine + new Vector3(0.104f, -0.046f, 0.026f), new Vector3(0.054f, 0.085f, 0.068f), 0.0055f * k);      // oblique
            Pair(chest + new Vector3(0.114f, -0.032f, -0.020f), new Vector3(0.064f, 0.112f, 0.078f), 0.0075f * k);     // lat
            Pair(upper + new Vector3(0.066f, 0.048f, -0.036f), new Vector3(0.076f, 0.058f, 0.058f), 0.0065f * k);      // trapezius
            Pair(upper + new Vector3(0.070f, 0.028f, 0.058f), new Vector3(0.074f, 0.013f, 0.028f), 0.0035f * k);       // clavicle ridge
            Pair(spine + new Vector3(0.030f, -0.048f, -0.082f), new Vector3(0.032f, 0.098f, 0.038f), 0.0045f * k);     // erector spinae
            Pair(neck + new Vector3(0.030f, -0.018f, 0.028f), new Vector3(0.030f, 0.052f, 0.030f), 0.0025f * k);       // sternocleidomastoid
            Pair(hips + new Vector3(0.076f, -0.048f, -0.070f), new Vector3(0.084f, 0.080f, 0.070f), 0.0075f * k);      // glutes

            // ---- arms (T-pose: the upper arm runs along +x for the left side). Straight arms, so no biceps peak:
            // one front mass for biceps and brachialis, one back mass for the triceps, a deltoid cap over the joint.
            foreach (var arm in new[] { "leftUpperArm", "rightUpperArm" })
            {
                Vector3 a; if (!o.TryGetValue(arm, out a)) continue;
                float s = a.x >= 0f ? 1f : -1f;
                Vector3 A(float dx, float dy, float dz) { return a + new Vector3(dx * s, dy, dz); }
                Add(A(0.030f, 0.008f, 0f), new Vector3(0.085f, 0.075f, 0.075f), 0.007f * k);       // deltoid cap
                Add(A(0.095f, 0.008f, 0.028f), new Vector3(0.125f, 0.050f, 0.052f), 0.0045f * k);  // biceps + brachialis
                Add(A(0.105f, -0.010f, -0.028f), new Vector3(0.125f, 0.050f, 0.052f), 0.0042f * k); // triceps
            }
            foreach (var fore in new[] { "leftLowerArm", "rightLowerArm" })
            {
                Vector3 a; if (!o.TryGetValue(fore, out a)) continue;
                float s = a.x >= 0f ? 1f : -1f;
                Add(a + new Vector3(0.075f * s, 0.008f, 0.008f), new Vector3(0.110f, 0.046f, 0.048f), 0.004f * k); // forearm flexor
            }

            // ---- legs: the quadriceps and hamstring balance each other, the calf sits high behind the knee
            foreach (var leg in new[] { "leftUpperLeg", "rightUpperLeg" })
            {
                Vector3 a; if (!o.TryGetValue(leg, out a)) continue;
                float s = a.x >= 0f ? 1f : -1f;
                Add(a + new Vector3(0f, -0.130f, 0.042f), new Vector3(0.066f, 0.150f, 0.052f), 0.0085f * k);        // quadriceps
                Add(a + new Vector3(0f, -0.140f, -0.042f), new Vector3(0.070f, 0.150f, 0.050f), 0.006f * k);         // hamstring
                Add(a + new Vector3(-0.046f * s, -0.080f, 0.006f), new Vector3(0.042f, 0.100f, 0.048f), 0.0045f * k); // adductor
                for (int m = -1; m <= 1; m += 2)
                    Add(a + new Vector3(m * 0.020f, -0.130f, 0.048f), new Vector3(0.006f, 0.110f, 0.028f), -0.0032f * k); // rectus femoris lines
                Add(a + new Vector3(-0.032f * s, -0.320f, 0.030f), new Vector3(0.032f, 0.055f, 0.036f), 0.0045f * k);  // vastus medialis above the knee
            }
            foreach (var shin in new[] { "leftLowerLeg", "rightLowerLeg" })
            {
                Vector3 a; if (!o.TryGetValue(shin, out a)) continue;
                Add(a + new Vector3(0f, -0.098f, -0.034f), new Vector3(0.052f, 0.110f, 0.048f), 0.009f * k);        // calf
                Add(a + new Vector3(0f, -0.090f, -0.036f), new Vector3(0.006f, 0.085f, 0.026f), -0.003f * k);       // calf split
                Add(a + new Vector3(0f, 0.006f, 0.044f), new Vector3(0.044f, 0.034f, 0.032f), 0.0035f * k);         // kneecap
            }
            return list;
        }
    }
}
