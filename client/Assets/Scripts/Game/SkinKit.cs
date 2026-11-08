using System.Collections.Generic;
using UnityEngine;

namespace Lemurian
{
    /// Skinned body parts: a limb segment whose lower rings share their weight with the joint bone below it, so a
    /// bent knee or elbow folds one surface instead of two rigid capsules meeting at an angle. Everything else on a
    /// character (plates, boots, hands, weapons) stays rigid on its pivot; only the skin and cloth tubes flex.
    public static class SkinKit
    {
        /// Rings down the bone's local -Y from y = 0 to the joint. `blend` is how many metres above the joint the
        /// child bone starts taking weight, reaching all of it at the joint: the last ring lands exactly on the
        /// child's first ring, so the two surfaces share an edge through the bend instead of cracking open.
        public static GameObject Limb(Transform vis, Transform bone, Transform child, Vector2[] profile,
                                      float blend, Material mat, string name)
        {
            int seg = 14;
            var go = new GameObject(name + "Skin");
            go.transform.SetParent(vis, false);
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            var weights = new List<BoneWeight>();

            float length = -profile[profile.Length - 1].y;
            var rows = new int[profile.Length][];
            float run = 0f;
            for (int i = 0; i < profile.Length; i++)
            {
                if (i > 0) run += (profile[i] - profile[i - 1]).magnitude;
                rows[i] = new int[seg + 1];
                float t = Mathf.Clamp01(length < 1e-4f ? 1f : -profile[i].y / length);
                // Above the blend window the ring rides the bone; over the window the child takes over completely,
                // so the seam ring moves with the lower limb and the bend folds the skin above it.
                float win = Mathf.Max(0.001f, blend / Mathf.Max(0.001f, length));
                float wChild = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - (1f - win)) / win));
                for (int s = 0; s <= seg; s++)
                {
                    float th = s / (float)seg * Mathf.PI * 2f, cs = Mathf.Cos(th), sn = Mathf.Sin(th);
                    var p = new Vector3(profile[i].x * cs, profile[i].y, profile[i].x * sn);
                    var nn = new Vector3(cs, 0.15f, sn).normalized;
                    verts.Add(go.transform.InverseTransformPoint(bone.TransformPoint(p)));
                    norms.Add(go.transform.InverseTransformDirection(bone.TransformDirection(nn)));
                    uvs.Add(new Vector2(s / (float)seg * Mathf.PI * 2f * Mathf.Max(0.05f, profile[i].x), run));
                    var bw = new BoneWeight { boneIndex0 = 0, weight0 = 1f - wChild, boneIndex1 = 1, weight1 = wChild };
                    weights.Add(bw);
                    rows[i][s] = verts.Count - 1;
                }
            }
            for (int i = 0; i < profile.Length - 1; i++)
                for (int s = 0; s < seg; s++)
                {
                    int a = rows[i][s], b = rows[i][s + 1], c = rows[i + 1][s + 1], d = rows[i + 1][s];
                    AddTri(tris, verts, norms, a, b, c);
                    AddTri(tris, verts, norms, a, c, d);
                }
            // A flat disc at the joint closes the tube. It sits inside the child's shoulder ring, so it is only
            // seen when a pose folds the joint hard, and it keeps a gap from opening at the seam.
            int joint = profile.Length - 1;
            float jy = profile[joint].y;
            var capW = new BoneWeight { boneIndex0 = 1, weight0 = 1f };
            int centre = verts.Count;
            verts.Add(go.transform.InverseTransformPoint(bone.TransformPoint(new Vector3(0f, jy, 0f))));
            norms.Add(go.transform.InverseTransformDirection(bone.TransformDirection(Vector3.down)));
            uvs.Add(new Vector2(0.5f, run));
            weights.Add(capW);
            for (int s = 0; s < seg; s++)
            {
                int a = rows[joint][s], b = rows[joint][s + 1];
                AddTri(tris, verts, norms, a, b, centre);
            }

            var mesh = new Mesh { name = name };
            if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
            mesh.boneWeights = weights.ToArray();
            // Vertices are authored in the visual's space, so the bind pose is each bone's rest transform relative
            // to the renderer. From there the skin math is the engine's.
            var m = go.transform.localToWorldMatrix;
            mesh.bindposes = new[] { bone.worldToLocalMatrix * m, child.worldToLocalMatrix * m };
            mesh.RecalculateBounds();
            var r = go.AddComponent<SkinnedMeshRenderer>();
            r.sharedMesh = mesh;
            r.bones = new[] { bone, child };
            r.rootBone = bone;
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            return go;
        }

        static void AddTri(List<int> tris, List<Vector3> verts, List<Vector3> norms, int a, int b, int c)
        {
            var cross = Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]);
            var n = norms[a] + norms[b] + norms[c];
            if (Vector3.Dot(cross, n) < 0f) { tris.Add(a); tris.Add(c); tris.Add(b); }
            else { tris.Add(a); tris.Add(b); tris.Add(c); }
        }

        /// Profile for a hanging segment: a shoulder/hip cap, a muscle bulge, and a taper that ends at the joint.
        /// `top` starts slightly below 0 and `end` is the joint depth, so two segments meet without a gap.
        public static Vector2[] Taper(float rTop, float rBulge, float rEnd, float length, float bulgeAt = 0.35f, float topPad = 0.02f)
        {
            var pts = new List<Vector2>();
            pts.Add(new Vector2(0.001f, topPad));
            pts.Add(new Vector2(rTop * 0.55f, topPad * 0.5f));
            int n = 8;
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n;
                float rr = t < bulgeAt
                    ? Mathf.Lerp(rTop, rBulge, Mathf.SmoothStep(0f, 1f, t / bulgeAt))
                    : Mathf.Lerp(rBulge, rEnd, Mathf.SmoothStep(0f, 1f, (t - bulgeAt) / (1f - bulgeAt)));
                pts.Add(new Vector2(rr, -t * length));
            }
            return pts.ToArray();
        }
    }
}
