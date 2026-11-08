using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lemurian
{
    /// Reads a .glb or .vrm (binary glTF) into a Unity hierarchy: nodes, skinned meshes, materials, textures and the humanoid bone map.
    /// Written here, no third-party code. Morph targets and MToon shading are ignored; base colour textures are used with URP Lit.
    public sealed class GlbModel
    {
        public GameObject Root;
        public readonly List<Material> Materials = new List<Material>();
        public readonly Dictionary<string, Transform> Bones = new Dictionary<string, Transform>(); // VRM humanoid name -> transform
    }

    public static class GlbLoader
    {
        sealed class Ctx
        {
            public Dictionary<string, object> J;
            public byte[] Bin;
            public List<object> Accessors, Views, Nodes, Meshes, Skins, Materials, Textures, Images;
            public Material[] Mats;
            public Texture2D[] Tex;
            public readonly Dictionary<string, KeyValuePair<Mesh, Material[]>> MeshCache = new Dictionary<string, KeyValuePair<Mesh, Material[]>>();
        }

        static readonly Dictionary<string, Ctx> Parsed = new Dictionary<string, Ctx>();

        /// Parsed JSON, binary, meshes, materials and textures are cached per file; each Load only builds a fresh node hierarchy.
        public static GlbModel Load(string path)
        {
            Ctx c;
            if (!Parsed.TryGetValue(path, out c)) { c = Parse(path); Parsed[path] = c; }
            return Build(c, path);
        }

        static Ctx Parse(string path)
        {
            var bytes = File.ReadAllBytes(path);
            if (BitConverter.ToUInt32(bytes, 0) != 0x46546C67) throw new Exception("not a glb: " + path);
            int off = 12; string json = null; byte[] bin = null;
            while (off + 8 <= bytes.Length)
            {
                int len = (int)BitConverter.ToUInt32(bytes, off), type = (int)BitConverter.ToUInt32(bytes, off + 4);
                if (type == 0x4E4F534A) json = System.Text.Encoding.UTF8.GetString(bytes, off + 8, len);
                else if (type == 0x004E4942) { bin = new byte[len]; Buffer.BlockCopy(bytes, off + 8, bin, 0, len); }
                off += 8 + ((len + 3) & ~3);
            }
            var c = new Ctx { J = MiniJson.Obj(MiniJson.Parse(json)), Bin = bin };
            c.Accessors = MiniJson.Arr(MiniJson.Get(c.J, "accessors")); c.Views = MiniJson.Arr(MiniJson.Get(c.J, "bufferViews"));
            c.Nodes = MiniJson.Arr(MiniJson.Get(c.J, "nodes")); c.Meshes = MiniJson.Arr(MiniJson.Get(c.J, "meshes"));
            c.Skins = MiniJson.Arr(MiniJson.Get(c.J, "skins")) ?? new List<object>();
            c.Materials = MiniJson.Arr(MiniJson.Get(c.J, "materials")) ?? new List<object>();
            c.Textures = MiniJson.Arr(MiniJson.Get(c.J, "textures")) ?? new List<object>();
            c.Images = MiniJson.Arr(MiniJson.Get(c.J, "images")) ?? new List<object>();
            c.Tex = new Texture2D[c.Images.Count];
            c.Mats = new Material[c.Materials.Count];
            return c;
        }

        static GlbModel Build(Ctx c, string path)
        {
            var model = new GlbModel();
            var root = new GameObject(Path.GetFileNameWithoutExtension(path));
            model.Root = root;
            var nodeGo = new GameObject[c.Nodes.Count];
            for (int i = 0; i < c.Nodes.Count; i++)
            {
                var n = c.Nodes[i]; nodeGo[i] = new GameObject(MiniJson.Get(n, "name") as string ?? "node" + i);
                ApplyTrs(nodeGo[i].transform, n);
            }
            var childOf = new HashSet<int>();
            for (int i = 0; i < c.Nodes.Count; i++)
            {
                var ch = MiniJson.Arr(MiniJson.Get(c.Nodes[i], "children"));
                if (ch == null) continue;
                foreach (var o in ch) { int k = MiniJson.Int(o); nodeGo[k].transform.SetParent(nodeGo[i].transform, false); childOf.Add(k); }
            }
            for (int i = 0; i < c.Nodes.Count; i++) if (!childOf.Contains(i)) nodeGo[i].transform.SetParent(root.transform, false);

            for (int i = 0; i < c.Nodes.Count; i++)
            {
                var n = c.Nodes[i]; var mi = MiniJson.Get(n, "mesh");
                if (mi == null) continue;
                int skinI = MiniJson.Get(n, "skin") != null ? MiniJson.Int(MiniJson.Get(n, "skin")) : -1;
                string key = MiniJson.Int(mi) + ":" + skinI; Mesh mesh; Material[] mats;
                if (!c.MeshCache.TryGetValue(key, out var cached)) { mesh = BuildMesh(c, MiniJson.Int(mi), skinI, out mats); c.MeshCache[key] = new KeyValuePair<Mesh, Material[]>(mesh, mats); }
                else { mesh = cached.Key; mats = cached.Value; }
                var skinIdx = MiniJson.Get(n, "skin");
                if (skinIdx != null)
                {
                    var sk = c.Skins[MiniJson.Int(skinIdx)]; var joints = MiniJson.Arr(MiniJson.Get(sk, "joints"));
                    var smr = nodeGo[i].AddComponent<SkinnedMeshRenderer>();
                    var bones = new Transform[joints.Count]; for (int j = 0; j < joints.Count; j++) bones[j] = nodeGo[MiniJson.Int(joints[j])].transform;
                    smr.bones = bones; smr.sharedMesh = mesh; smr.sharedMaterials = mats;
                    var skel = MiniJson.Get(sk, "skeleton"); smr.rootBone = skel != null ? nodeGo[MiniJson.Int(skel)].transform : bones[0];
                    smr.updateWhenOffscreen = true;
                }
                else { nodeGo[i].AddComponent<MeshFilter>().sharedMesh = mesh; nodeGo[i].AddComponent<MeshRenderer>().sharedMaterials = mats; }
            }

            // humanoid map: VRM 1.0 (VRMC_vrm) or 0.x (VRM)
            var ext = MiniJson.Obj(MiniJson.Get(c.J, "extensions"));
            if (ext != null)
            {
                var v1 = MiniJson.Get(ext, "VRMC_vrm");
                if (v1 != null)
                {
                    var hb = MiniJson.Obj(MiniJson.Get(MiniJson.Get(v1, "humanoid"), "humanBones"));
                    if (hb != null) foreach (var kv in hb) model.Bones[kv.Key] = nodeGo[MiniJson.Int(MiniJson.Get(kv.Value, "node"))].transform;
                }
                var v0 = MiniJson.Get(ext, "VRM");
                if (v0 != null)
                {
                    var hb = MiniJson.Arr(MiniJson.Get(MiniJson.Get(v0, "humanoid"), "humanBones"));
                    if (hb != null) foreach (var b in hb) model.Bones[MiniJson.Get(b, "bone") as string] = nodeGo[MiniJson.Int(MiniJson.Get(b, "node"))].transform;
                }
            }
            return model;
        }

        static void ApplyTrs(Transform t, object n)
        {
            var m = MiniJson.Arr(MiniJson.Get(n, "matrix"));
            if (m != null)
            {
                var mt = new Matrix4x4();
                for (int i = 0; i < 16; i++) mt[i % 4, i / 4] = (float)MiniJson.Num(m[i]);
                mt = Flip(mt);
                t.localPosition = new Vector3(mt.m03, mt.m13, mt.m23);
                t.localRotation = mt.rotation; t.localScale = mt.lossyScale;
                return;
            }
            var tr = MiniJson.Arr(MiniJson.Get(n, "translation")); var ro = MiniJson.Arr(MiniJson.Get(n, "rotation")); var sc = MiniJson.Arr(MiniJson.Get(n, "scale"));
            if (tr != null) t.localPosition = new Vector3((float)MiniJson.Num(tr[0]), (float)MiniJson.Num(tr[1]), -(float)MiniJson.Num(tr[2]));
            if (ro != null) t.localRotation = new Quaternion(-(float)MiniJson.Num(ro[0]), -(float)MiniJson.Num(ro[1]), (float)MiniJson.Num(ro[2]), (float)MiniJson.Num(ro[3]));
            if (sc != null) t.localScale = new Vector3((float)MiniJson.Num(sc[0]), (float)MiniJson.Num(sc[1]), (float)MiniJson.Num(sc[2]));
        }

        static Matrix4x4 Flip(Matrix4x4 m)
        {
            for (int r = 0; r < 4; r++) for (int cc = 0; cc < 4; cc++) if ((r == 2) != (cc == 2)) m[r, cc] = -m[r, cc];
            return m;
        }

        // ------------------------------------------------------------------ accessors

        static float[] ReadF(Ctx c, int ai, out int comps)
        {
            var a = c.Accessors[ai]; int count = MiniJson.Int(MiniJson.Get(a, "count")), ct = MiniJson.Int(MiniJson.Get(a, "componentType"));
            comps = Comps(MiniJson.Get(a, "type") as string);
            bool norm = MiniJson.Get(a, "normalized") is bool b && b;
            var bv = c.Views[MiniJson.Int(MiniJson.Get(a, "bufferView"))];
            int start = MiniJson.Int(MiniJson.Get(bv, "byteOffset")) + MiniJson.Int(MiniJson.Get(a, "byteOffset"));
            int size = ct == 5126 || ct == 5125 ? 4 : ct == 5123 || ct == 5122 ? 2 : 1;
            int stride = MiniJson.Int(MiniJson.Get(bv, "byteStride")); if (stride == 0) stride = size * comps;
            var o = new float[count * comps];
            for (int i = 0; i < count; i++)
                for (int k = 0; k < comps; k++)
                {
                    int p = start + i * stride + k * size; float v;
                    switch (ct)
                    {
                        case 5126: v = BitConverter.ToSingle(c.Bin, p); break;
                        case 5125: v = BitConverter.ToUInt32(c.Bin, p); break;
                        case 5123: v = BitConverter.ToUInt16(c.Bin, p); if (norm) v /= 65535f; break;
                        case 5122: v = BitConverter.ToInt16(c.Bin, p); if (norm) v = Mathf.Max(v / 32767f, -1f); break;
                        case 5121: v = c.Bin[p]; if (norm) v /= 255f; break;
                        default: v = (sbyte)c.Bin[p]; if (norm) v = Mathf.Max(v / 127f, -1f); break;
                    }
                    o[i * comps + k] = v;
                }
            return o;
        }

        static int Comps(string t) { switch (t) { case "SCALAR": return 1; case "VEC2": return 2; case "VEC3": return 3; case "VEC4": return 4; case "MAT4": return 16; default: return 1; } }

        // ------------------------------------------------------------------ meshes

        /// VRM 1.0 stores the blend-shape names in the mesh's extras, in the same order as the morph targets.
        static List<string> TargetNames(object mesh)
        {
            var names = new List<string>();
            var extras = MiniJson.Get(mesh, "extras");
            if (extras == null) return names;
            var arr = MiniJson.Get(MiniJson.Obj(extras), "targetNames");
            if (arr == null) return names;
            foreach (var o in MiniJson.Arr(arr)) names.Add(o as string ?? "");
            return names;
        }

        static Mesh BuildMesh(Ctx c, int mi, int skin, out Material[] mats)
        {
            var m = c.Meshes[mi]; var prims = MiniJson.Arr(MiniJson.Get(m, "primitives"));
            var V = new List<Vector3>(); var N = new List<Vector3>(); var UV = new List<Vector2>(); var BW = new List<BoneWeight>();
            var subs = new List<int[]>(); var matList = new List<Material>();
            // glTF morph targets (VRM expressions: the mouth shapes A/I/U/E/O, blinks, brows). Each target is a
            // per-vertex delta; Unity wants one blend-shape frame per target for the whole mesh, so the per-primitive
            // deltas are collected here and stitched together after the vertex list is complete.
            int targets = 0; var primTargets = new List<List<Vector3[]>>(); var primTargetNormals = new List<List<Vector3[]>>(); var primBase = new List<int>();
            var deltaCache = new Dictionary<int, Vector3[]>(); var deltaNCache = new Dictionary<int, Vector3[]>();
            Vector3[] Deltas(int ai, int n)
            {
                Vector3[] got; if (deltaCache.TryGetValue(ai, out got)) return got;
                var f = ReadF(c, ai, out _); int k = Mathf.Min(n, f.Length / 3); got = new Vector3[n];
                for (int i = 0; i < k; i++) got[i] = new Vector3(f[i * 3], f[i * 3 + 1], -f[i * 3 + 2]);
                deltaCache[ai] = got; return got;
            }
            Vector3[] DeltasN(int ai, int n)
            {
                Vector3[] got; if (deltaNCache.TryGetValue(ai, out got)) return got;
                var f = ReadF(c, ai, out _); int k = Mathf.Min(n, f.Length / 3); got = new Vector3[n];
                for (int i = 0; i < k; i++) got[i] = new Vector3(f[i * 3], f[i * 3 + 1], -f[i * 3 + 2]);
                deltaNCache[ai] = got; return got;
            }
            foreach (var p in prims)
            {
                var attr = MiniJson.Obj(MiniJson.Get(p, "attributes")); int baseV = V.Count; primBase.Add(baseV);
                var pos = ReadF(c, MiniJson.Int(attr["POSITION"]), out _); int n = pos.Length / 3;
                for (int i = 0; i < n; i++) V.Add(new Vector3(pos[i * 3], pos[i * 3 + 1], -pos[i * 3 + 2]));
                if (attr.ContainsKey("NORMAL")) { var nr = ReadF(c, MiniJson.Int(attr["NORMAL"]), out _); for (int i = 0; i < n; i++) N.Add(new Vector3(nr[i * 3], nr[i * 3 + 1], -nr[i * 3 + 2])); }
                else for (int i = 0; i < n; i++) N.Add(Vector3.up);
                if (attr.ContainsKey("TEXCOORD_0")) { var uv = ReadF(c, MiniJson.Int(attr["TEXCOORD_0"]), out _); for (int i = 0; i < n; i++) UV.Add(new Vector2(uv[i * 2], 1f - uv[i * 2 + 1])); }
                else for (int i = 0; i < n; i++) UV.Add(Vector2.zero);
                if (skin >= 0 && attr.ContainsKey("JOINTS_0") && attr.ContainsKey("WEIGHTS_0"))
                {
                    var jt = ReadF(c, MiniJson.Int(attr["JOINTS_0"]), out _); var wt = ReadF(c, MiniJson.Int(attr["WEIGHTS_0"]), out _);
                    for (int i = 0; i < n; i++)
                        BW.Add(new BoneWeight { boneIndex0 = (int)jt[i * 4], boneIndex1 = (int)jt[i * 4 + 1], boneIndex2 = (int)jt[i * 4 + 2], boneIndex3 = (int)jt[i * 4 + 3], weight0 = wt[i * 4], weight1 = wt[i * 4 + 1], weight2 = wt[i * 4 + 2], weight3 = wt[i * 4 + 3] });
                }
                else if (skin >= 0) for (int i = 0; i < n; i++) BW.Add(new BoneWeight { boneIndex0 = 0, weight0 = 1f });
                int[] idx;
                if (MiniJson.Get(p, "indices") != null) { var f = ReadF(c, MiniJson.Int(MiniJson.Get(p, "indices")), out _); idx = new int[f.Length]; for (int i = 0; i < f.Length; i++) idx[i] = (int)f[i]; }
                else { idx = new int[n]; for (int i = 0; i < n; i++) idx[i] = i; }
                var tri = new int[idx.Length];
                for (int i = 0; i + 2 < idx.Length; i += 3) { tri[i] = idx[i] + baseV; tri[i + 1] = idx[i + 2] + baseV; tri[i + 2] = idx[i + 1] + baseV; }
                subs.Add(tri);
                matList.Add(MaterialFor(c, MiniJson.Get(p, "material") != null ? MiniJson.Int(MiniJson.Get(p, "material")) : -1));

                var tgs = MiniJson.Arr(MiniJson.Get(p, "targets"));
                var pv = new List<Vector3[]>(); var pn = new List<Vector3[]>();
                int count = tgs != null ? tgs.Count : 0;
                for (int t = 0; t < count; t++)
                {
                    var to = MiniJson.Obj(tgs[t]); Vector3[] dv = null, dn = null;
                    if (MiniJson.Get(to, "POSITION") != null) dv = Deltas(MiniJson.Int(MiniJson.Get(to, "POSITION")), n);
                    if (MiniJson.Get(to, "NORMAL") != null) dn = DeltasN(MiniJson.Int(MiniJson.Get(to, "NORMAL")), n);
                    pv.Add(dv); pn.Add(dn);
                }
                if (count > targets) targets = count;
                primTargets.Add(pv); primTargetNormals.Add(pn);
            }
            var mesh = new Mesh { name = MiniJson.Get(m, "name") as string ?? "mesh", indexFormat = V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(V); mesh.SetNormals(N); mesh.SetUVs(0, UV);
            if (targets > 0)
            {
                var names = TargetNames(m);
                for (int t = 0; t < targets; t++)
                {
                    var dv = new Vector3[V.Count]; var dn = new Vector3[V.Count]; bool anyN = false;
                    for (int p = 0; p < primTargets.Count; p++)
                    {
                        int b0 = primBase[p];
                        if (t < primTargets[p].Count)
                        {
                            var src = primTargets[p][t];
                            if (src != null) for (int i = 0; i < src.Length && b0 + i < dv.Length; i++) dv[b0 + i] = src[i];
                            if (t < primTargetNormals[p].Count && primTargetNormals[p][t] != null)
                            {
                                anyN = true; var sn = primTargetNormals[p][t];
                                for (int i = 0; i < sn.Length && b0 + i < dn.Length; i++) dn[b0 + i] = sn[i];
                            }
                        }
                    }
                    mesh.AddBlendShapeFrame(t < names.Count && !string.IsNullOrEmpty(names[t]) ? names[t] : "target" + t, 100f, dv, anyN ? dn : null, null);
                }
            }
            mesh.subMeshCount = subs.Count; for (int i = 0; i < subs.Count; i++) mesh.SetTriangles(subs[i], i);
            if (skin >= 0)
            {
                mesh.boneWeights = BW.ToArray();
                var sk = c.Skins[skin]; var ibm = ReadF(c, MiniJson.Int(MiniJson.Get(sk, "inverseBindMatrices")), out _);
                var bp = new Matrix4x4[ibm.Length / 16];
                for (int i = 0; i < bp.Length; i++) { var mt = new Matrix4x4(); for (int k = 0; k < 16; k++) mt[k % 4, k / 4] = ibm[i * 16 + k]; bp[i] = Flip(mt); }
                mesh.bindposes = bp;
            }
            mesh.RecalculateBounds();
            mats = matList.ToArray();
            return mesh;
        }

        // ------------------------------------------------------------------ materials and textures

        static Texture2D TexFor(Ctx c, int ti)
        {
            if (ti < 0) return null;
            int img = MiniJson.Int(MiniJson.Get(c.Textures[ti], "source"));
            if (c.Tex[img] != null) return c.Tex[img];
            var im = c.Images[img]; var bv = c.Views[MiniJson.Int(MiniJson.Get(im, "bufferView"))];
            int off = MiniJson.Int(MiniJson.Get(bv, "byteOffset")), len = MiniJson.Int(MiniJson.Get(bv, "byteLength"));
            var data = new byte[len]; Buffer.BlockCopy(c.Bin, off, data, 0, len);
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, true); t.LoadImage(data);
            t.wrapMode = TextureWrapMode.Repeat; t.filterMode = FilterMode.Bilinear; t.anisoLevel = 4;
            return c.Tex[img] = t;
        }

        static Material MaterialFor(Ctx c, int mi)
        {
            if (mi < 0) return Art.Mat(Color.white);
            if (c.Mats[mi] != null) return c.Mats[mi];
            var d = c.Materials[mi]; var pbr = MiniJson.Get(d, "pbrMetallicRoughness");
            bool unlit = MiniJson.Obj(MiniJson.Get(d, "extensions")) is Dictionary<string, object> ex && ex.ContainsKey("KHR_materials_unlit");
            var sh = (unlit ? Shader.Find("Universal Render Pipeline/Unlit") : null) ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var m = new Material(sh) { name = MiniJson.Get(d, "name") as string ?? "mat" + mi };
            var col = Color.white; var cf = MiniJson.Arr(MiniJson.Get(pbr, "baseColorFactor"));
            if (cf != null) col = new Color((float)MiniJson.Num(cf[0]), (float)MiniJson.Num(cf[1]), (float)MiniJson.Num(cf[2]), (float)MiniJson.Num(cf[3], 1));
            var bt = MiniJson.Get(pbr, "baseColorTexture"); var tex = bt != null ? TexFor(c, MiniJson.Int(MiniJson.Get(bt, "index"))) : null;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            if (m.HasProperty("_BaseMap") && tex != null) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0f);
            if (m.HasProperty("_SpecularHighlights")) m.SetFloat("_SpecularHighlights", 0f);
            if (m.HasProperty("_EnvironmentReflections")) m.SetFloat("_EnvironmentReflections", 0f);
            m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            string mode = MiniJson.Get(d, "alphaMode") as string;
            if (mode == "MASK" || mode == "BLEND")
            {
                if (m.HasProperty("_AlphaClip")) m.SetFloat("_AlphaClip", 1f);
                if (m.HasProperty("_Cutoff")) m.SetFloat("_Cutoff", mode == "MASK" ? (float)MiniJson.Num(MiniJson.Get(d, "alphaCutoff"), 0.5) : 0.4f);
                m.EnableKeyword("_ALPHATEST_ON"); m.renderQueue = 2450;
            }
            if (MiniJson.Get(d, "doubleSided") is bool ds && ds && m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
            return c.Mats[mi] = m;
        }
    }
}
