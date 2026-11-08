using System.Collections.Generic;
using UnityEngine;

namespace Lemurian
{
    /// A garment cut from the body itself: the body's own triangles in a region, pushed out along their normals and skinned to the same bones,
    /// so it follows the figure exactly in every pose (owner: "bajunya harus ngikutin bentuk badan"). Decorations are laid over it.
    public static class Shell
    {
        public enum Part { Other, Trunk, Hips, Neck, Shoulder, UpperArm, LowerArm, Hand, UpperLeg, LowerLeg, Foot, Head }

        static Part Classify(string bone)
        {
            if (bone == null) return Part.Other;
            if (bone == "spine" || bone == "chest" || bone == "upperChest") return Part.Trunk;
            if (bone == "hips") return Part.Hips;
            if (bone == "neck") return Part.Neck;
            if (bone.EndsWith("Shoulder")) return Part.Shoulder;
            if (bone.EndsWith("UpperArm")) return Part.UpperArm;
            if (bone.EndsWith("LowerArm")) return Part.LowerArm;
            if (bone.EndsWith("UpperLeg")) return Part.UpperLeg;
            if (bone.EndsWith("LowerLeg")) return Part.LowerLeg;
            if (bone.EndsWith("Foot") || bone.EndsWith("Toes")) return Part.Foot;
            if (bone == "head" || bone.EndsWith("Eye") || bone == "jaw") return Part.Head;
            if (bone.Contains("Hand") || bone.Contains("Thumb") || bone.Contains("Index") || bone.Contains("Middle") || bone.Contains("Ring") || bone.Contains("Little")) return Part.Hand;
            return Part.Other;
        }

        /// Per-vertex view handed to the region test: bind-pose position (model units) and the weight of each body part.
        public struct V
        {
            public Vector3 Pos; public float[] W;
            public float Of(Part p) { return W[(int)p]; }
        }

        /// Builds one shell per body mesh that has triangles in the region. `vBase`: texture v starts at this height (bands line up with their motif).
        public static List<SkinnedMeshRenderer> Build(GlbModel m, string name, Material mat, float thickness, System.Func<V, bool> keep, float vBase = 0f, bool alongX = false)
        {
            var made = new List<SkinnedMeshRenderer>();
            if (m == null || m.Root == null) return made;
            var nameOf = new Dictionary<Transform, string>();
            foreach (var kv in m.Bones) if (kv.Value != null) nameOf[kv.Value] = kv.Key;
            int parts = System.Enum.GetValues(typeof(Part)).Length;
            foreach (var smr in m.Root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = smr.sharedMesh;
                if (mesh == null || mesh.boneWeights == null || mesh.boneWeights.Length != mesh.vertexCount) continue;
                if (smr.name.EndsWith("Shell")) continue;
                var bones = smr.bones;
                var partOf = new Part[bones.Length];
                for (int b = 0; b < bones.Length; b++)
                {
                    // secondary bones (VRoid bust and skirt springs, twist bones) take the part of their nearest humanoid ancestor
                    var walk = bones[b]; string bn = null;
                    while (walk != null && !nameOf.TryGetValue(walk, out bn)) walk = walk.parent;
                    partOf[b] = bn != null ? Classify(bn) : Part.Other;
                }
                var verts = mesh.vertices; var norms = mesh.normals; var bw = mesh.boneWeights;
                bool hasN = norms != null && norms.Length == verts.Length;
                var pass = new bool[verts.Length];
                var vv = new V { W = new float[parts] };
                int passed = 0;
                for (int i = 0; i < verts.Length; i++)
                {
                    for (int k = 0; k < parts; k++) vv.W[k] = 0f;
                    var w = bw[i];
                    if (w.boneIndex0 < bones.Length) vv.W[(int)partOf[w.boneIndex0]] += w.weight0;
                    if (w.boneIndex1 < bones.Length) vv.W[(int)partOf[w.boneIndex1]] += w.weight1;
                    if (w.boneIndex2 < bones.Length) vv.W[(int)partOf[w.boneIndex2]] += w.weight2;
                    if (w.boneIndex3 < bones.Length) vv.W[(int)partOf[w.boneIndex3]] += w.weight3;
                    vv.Pos = verts[i];
                    pass[i] = keep(vv);
                    if (pass[i]) passed++;
                }
                if (passed < 3) continue;
                // triangles with all three corners in the region
                var remap = new int[verts.Length]; for (int i = 0; i < remap.Length; i++) remap[i] = -1;
                var outV = new List<Vector3>(); var outN = new List<Vector3>(); var outUV = new List<Vector2>(); var outW = new List<BoneWeight>(); var outT = new List<int>();
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var tri = mesh.GetTriangles(s);
                    for (int t = 0; t + 2 < tri.Length; t += 3)
                    {
                        int a = tri[t], b = tri[t + 1], c = tri[t + 2];
                        if (!(pass[a] && pass[b] && pass[c])) continue;
                        foreach (int idx in new[] { a, b, c })
                        {
                            if (remap[idx] < 0)
                            {
                                remap[idx] = outV.Count;
                                var n = hasN ? norms[idx] : Vector3.up;
                                var p = verts[idx] + n * thickness;
                                outV.Add(p); outN.Add(n); outW.Add(bw[idx]);
                                if (alongX) { float a2 = Mathf.Atan2(p.z, p.y) / (Mathf.PI * 2f) + 0.5f; outUV.Add(new Vector2(a2, Mathf.Abs(p.x) - vBase)); }
                                else { float ang = Mathf.Atan2(p.z, p.x) / (Mathf.PI * 2f) + 0.5f; outUV.Add(new Vector2(ang, p.y - vBase)); }
                            }
                            outT.Add(remap[idx]);
                        }
                    }
                }
                if (outT.Count == 0) continue;
                var shell = new Mesh { name = name, indexFormat = outV.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                shell.SetVertices(outV); shell.SetNormals(outN); shell.SetUVs(0, outUV); shell.boneWeights = outW.ToArray(); shell.bindposes = mesh.bindposes;
                shell.SetTriangles(outT, 0); shell.RecalculateBounds();
                var go = new GameObject(name + "Shell");
                go.transform.SetParent(smr.transform.parent, false);
                go.transform.localPosition = smr.transform.localPosition; go.transform.localRotation = smr.transform.localRotation; go.transform.localScale = smr.transform.localScale;
                var r = go.AddComponent<SkinnedMeshRenderer>();
                r.bones = bones; r.rootBone = smr.rootBone; r.sharedMesh = shell; r.sharedMaterial = mat; r.updateWhenOffscreen = true;
                made.Add(r);
            }
            return made;
        }

        /// Height of a humanoid bone in the mesh's bind space (model units), for region thresholds.
        public static float BoneY(GlbModel m, string bone, float fallback)
        {
            Transform t;
            if (!m.Bones.TryGetValue(bone, out t) || t == null) return fallback;
            foreach (var smr in m.Root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var bones = smr.bones; var bp = smr.sharedMesh != null ? smr.sharedMesh.bindposes : null;
                if (bp == null) continue;
                for (int b = 0; b < bones.Length && b < bp.Length; b++) if (bones[b] == t) return ((Vector3)bp[b].inverse.GetColumn(3)).y;
            }
            return fallback;
        }
    }
}
