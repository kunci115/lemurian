using System.Collections.Generic;
using UnityEngine;

namespace Lemurian
{
    /// Heroic build for the VRoid bodies (owner: V-shaped trunk, broad shoulders, muscular limbs).
    /// Vertices are re-shaped in the bind pose around each humanoid bone's origin, so no bone is scaled and nothing shears when a joint bends.
    /// VRM bodies are normalised (bones have no rotation in the T-pose), so each bone's axes are the model's axes: arms run along x, trunk and legs along y.
    public static class Physique
    {
        /// Per-bone scale about the bone origin: x width, y along the trunk, z depth (arms: y and z are the girth).
        static readonly Dictionary<string, Vector3> Build = new Dictionary<string, Vector3>
        {
            { "hips", new Vector3(1.0f, 1f, 1.0f) },
            { "spine", new Vector3(0.96f, 1f, 1.0f) },
            { "chest", new Vector3(1.22f, 1f, 1.06f) },
            { "upperChest", new Vector3(1.30f, 1f, 1.08f) },     // wide, not deep: depth here reads as a bust
            { "neck", new Vector3(1.25f, 1f, 1.25f) },
            { "leftShoulder", new Vector3(1.15f, 1.45f, 1.45f) }, { "rightShoulder", new Vector3(1.15f, 1.45f, 1.45f) },
            { "leftUpperArm", new Vector3(1.0f, 1.55f, 1.55f) }, { "rightUpperArm", new Vector3(1.0f, 1.55f, 1.55f) },
            { "leftLowerArm", new Vector3(1.0f, 1.42f, 1.42f) }, { "rightLowerArm", new Vector3(1.0f, 1.42f, 1.42f) },
            { "leftHand", new Vector3(1.0f, 1.1f, 1.1f) }, { "rightHand", new Vector3(1.0f, 1.1f, 1.1f) },
            { "leftUpperLeg", new Vector3(1.22f, 1f, 1.22f) }, { "rightUpperLeg", new Vector3(1.22f, 1f, 1.22f) },
            { "leftLowerLeg", new Vector3(1.18f, 1f, 1.18f) }, { "rightLowerLeg", new Vector3(1.18f, 1f, 1.18f) },
        };

        /// Women keep an athletic rather than a massive build: a little more shoulder and limb, the waist taken in.
        static readonly Dictionary<string, Vector3> BuildF = new Dictionary<string, Vector3>
        {
            // hourglass, not a V: waist taken in, hips and thighs kept full, shoulders as modelled, limbs only slightly toned
            { "hips", new Vector3(1.05f, 1f, 1.04f) },
            { "spine", new Vector3(0.9f, 1f, 0.95f) },
            { "chest", new Vector3(1.0f, 1f, 1.0f) },
            { "upperChest", new Vector3(1.0f, 1f, 1.0f) },
            { "neck", new Vector3(1.0f, 1f, 1.0f) },
            { "leftUpperArm", new Vector3(1.0f, 1.06f, 1.06f) }, { "rightUpperArm", new Vector3(1.0f, 1.06f, 1.06f) },
            { "leftLowerArm", new Vector3(1.0f, 1.04f, 1.04f) }, { "rightLowerArm", new Vector3(1.0f, 1.04f, 1.04f) },
            { "leftUpperLeg", new Vector3(1.06f, 1f, 1.06f) }, { "rightUpperLeg", new Vector3(1.06f, 1f, 1.06f) },
            { "leftLowerLeg", new Vector3(1.03f, 1f, 1.03f) }, { "rightLowerLeg", new Vector3(1.03f, 1f, 1.03f) },
        };

        static Dictionary<string, Vector3> Table(bool female) { return female ? BuildF : Build; }

        /// Girth factor of a limb (the larger of its two cross axes), for fitting armor pivots to the new body.
        public static float Girth(string bone, bool female = false)
        {
            Vector3 s;
            if (!Table(female).TryGetValue(bone, out s)) return 1f;
            return bone.Contains("Arm") || bone.Contains("Shoulder") || bone.Contains("Hand") ? s.y : s.x;
        }
        public static float Depth(string bone, bool female = false) { Vector3 s; return Table(female).TryGetValue(bone, out s) ? s.z : 1f; }

        public static void Apply(GlbModel m, bool female = false, float strength = 1f)
        {
            if (m == null || m.Root == null) return;
            var scaleOf = new Dictionary<Transform, Vector3>();
            foreach (var kv in Table(female)) { Transform t; if (m.Bones.TryGetValue(kv.Key, out t) && t != null) scaleOf[t] = Vector3.Lerp(Vector3.one, kv.Value, strength); }
            foreach (var smr in m.Root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = smr.sharedMesh;
                if (mesh == null || mesh.bindposes == null || mesh.bindposes.Length == 0) continue;
                var bones = smr.bones; var bp = mesh.bindposes;
                int nb = Mathf.Min(bones.Length, bp.Length);
                var origins = new Vector3[nb]; var scales = new Vector3[nb];
                for (int b = 0; b < nb; b++)
                {
                    origins[b] = bp[b].inverse.GetColumn(3);
                    Vector3 s;
                    scales[b] = bones[b] != null && scaleOf.TryGetValue(bones[b], out s) ? s : Vector3.one;
                }
                var v = mesh.vertices; var n = mesh.normals; var w = mesh.boneWeights;
                if (w == null || w.Length != v.Length) continue;
                bool hasN = n != null && n.Length == v.Length;
                for (int i = 0; i < v.Length; i++)
                {
                    var p = v[i]; var acc = Vector3.zero; var nacc = Vector3.zero; float tot = 0f;
                    var bw = w[i];
                    for (int k = 0; k < 4; k++)
                    {
                        int b = k == 0 ? bw.boneIndex0 : k == 1 ? bw.boneIndex1 : k == 2 ? bw.boneIndex2 : bw.boneIndex3;
                        float wt = k == 0 ? bw.weight0 : k == 1 ? bw.weight1 : k == 2 ? bw.weight2 : bw.weight3;
                        if (wt <= 0f || b < 0 || b >= nb) continue;
                        var s = scales[b]; var o = origins[b];
                        acc += wt * (o + Vector3.Scale(p - o, s));
                        if (hasN) nacc += wt * new Vector3(n[i].x / s.x, n[i].y / s.y, n[i].z / s.z);
                        tot += wt;
                    }
                    if (tot > 0f) { v[i] = acc / tot; if (hasN) n[i] = nacc.normalized; }
                }
                var copy = Object.Instantiate(mesh);
                copy.name = mesh.name + "_built";
                copy.vertices = v; if (hasN) copy.normals = n;
                copy.RecalculateBounds();
                smr.sharedMesh = copy;
            }
        }
    }
}
