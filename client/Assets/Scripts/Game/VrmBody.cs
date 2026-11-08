using System.IO;
using UnityEngine;

namespace Lemurian
{
    /// Player body loaded from a VRM made in VRoid Studio (StreamingAssets/Characters). Falls back to the procedural body when the file is missing.
    public static class VrmBody
    {
        static readonly System.Collections.Generic.Dictionary<string, GlbModel> Cache = new System.Collections.Generic.Dictionary<string, GlbModel>();

        static GlbModel Instance(string name) { return GlbLoader.Load(PathFor(name)); }

        static void Fit(Transform t, float x, float y, float z) { t.localScale = new Vector3(x, y, z); }

        /// VRoid skin materials ship matte (specular off, smoothness 0), which flattens every sculpted muscle.
        /// The body keeps a soft sheen instead: enough for the relief to catch the sun, not enough to look wet.
        static void SkinSheen(GlbModel m)
        {
            foreach (var smr in m.Root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if ((smr.name ?? "").IndexOf("Body", System.StringComparison.Ordinal) < 0) continue;
                foreach (var mt in smr.sharedMaterials)
                {
                    if (mt == null) continue;
                    if (mt.HasProperty("_Smoothness")) mt.SetFloat("_Smoothness", 0.3f);
                    if (mt.HasProperty("_Glossiness")) mt.SetFloat("_Glossiness", 0.3f);
                    if (mt.HasProperty("_SpecularHighlights")) mt.SetFloat("_SpecularHighlights", 1f);
                    // a touch under white: the sculpted shading needs latitude under the flat outpost light
                    if (mt.HasProperty("_BaseColor")) { var c = mt.GetColor("_BaseColor"); mt.SetColor("_BaseColor", new Color(c.r * 0.94f, c.g * 0.94f, c.b * 0.94f, c.a)); }
                    mt.DisableKeyword("_SPECULARHIGHLIGHTS_OFF");
                }
            }
        }

        public static string PathFor(string name) { return Path.Combine(Application.streamingAssetsPath, "Characters", name + ".vrm"); }
        public static bool Has(string name) { return File.Exists(PathFor(name)); }

        public static GameObject Build(string name, bool me, float scale, int cls, byte[] look, bool armed, byte[] app = null)
        {
            app = Appearance.Normalise(app);
            if (app[Appearance.Gender] == 1 && Has(name.Replace("_Male", "_Female"))) name = name.Replace("_Male", "_Female");
            if (!Has(name)) return null;
            GlbModel m;
            try { m = Instance(name); }
            catch (System.Exception e) { Debug.LogWarning("VRM load failed: " + e.Message); return null; }

            var root = new GameObject(me ? "Me" : "Player");
            var vis = new GameObject("Visual").transform; vis.SetParent(root.transform, false);
            m.Root.transform.SetParent(vis, false);
            m.Root.transform.localRotation = Quaternion.Euler(0, 180f, 0);           // VRM faces +Z in glTF; flipping Z turns it, so turn it back
            Transform B(string n) { Transform t; return m.Bones.TryGetValue(n, out t) ? t : null; }
            Appearance.Apply(m.Root.transform, vis, app);
            bool female = app[Appearance.Gender] == 1;
            Anatomy.Apply(m, female);   // muscle relief first, so the heroic build scales the bumps with the limb under them
            SkinSheen(m);               // bare skin keeps a little highlight, so the sculpt has something to catch
            if (System.Environment.GetEnvironmentVariable("LEMURIAN_SLIM") == null) Physique.Apply(m, female);   // heroic build: broad chest, muscular limbs (athletic for women)

            var hips = B("hips"); float hipH = hips != null ? hips.position.y - root.transform.position.y : 1f;
            float s = hipH > 0.1f ? 1.0f / hipH : 1f;
            m.Root.transform.localScale = Vector3.one * s;
            root.transform.localScale = Vector3.one * 0.98f * scale;

            // relax the T-pose: bring the upper arms down beside the body
            foreach (var side in new[] { "left", "right" })
            {
                var up = B(side + "UpperArm"); var lo = B(side + "LowerArm");
                if (up == null || lo == null) continue;
                var dir = (lo.position - up.position).normalized;
                var target = new Vector3(side == "left" ? -0.16f : 0.16f, -1f, 0.05f).normalized;
                up.rotation = Quaternion.FromToRotation(dir, target) * up.rotation;
                if (lo != null)
                {
                    var hand = B(side + "Hand");
                    if (hand != null) { var d2 = (hand.position - lo.position).normalized; var t2 = new Vector3(0, -1f, 0.35f).normalized; lo.rotation = Quaternion.FromToRotation(d2, t2) * lo.rotation; }
                }
            }

            if (System.Environment.GetEnvironmentVariable("LEMURIAN_BONEDBG") != null)
                foreach (var kv in m.Bones) Debug.Log("BONE " + kv.Key + " " + vis.InverseTransformPoint(kv.Value.position).ToString("F3"));
            var tint = root.AddComponent<VrmTint>();
            foreach (var r in m.Root.GetComponentsInChildren<Renderer>()) foreach (var mt in r.sharedMaterials) if (mt != null && mt.HasProperty("_BaseColor") && !tint.Mats.Contains(mt)) { tint.Mats.Add(mt); tint.Base.Add(mt.GetColor("_BaseColor")); }
            var a = root.AddComponent<ActorAnim>();
            a.Visual = vis; a.WorldSwing = true;
            VrmFace.Attach(root);   // talking mouth for NPC speech (LLM voice arrives later through Say/SpeakLevel)
            // the character faces the root's +Z; legs/arms swing about the root's right axis (x).
            a.LegL = B("leftUpperLeg"); a.LegR = B("rightUpperLeg"); a.KneeL = B("leftLowerLeg"); a.KneeR = B("rightLowerLeg"); a.ArmL = B("leftUpperArm"); a.ArmR = B("rightUpperArm");
            a.Hips = B("hips"); a.Spine = B("spine"); a.Chest = B("chest") ?? B("upperChest"); a.Head = B("head"); a.FootL = B("leftFoot"); a.FootR = B("rightFoot");

            // Pivots on the bones, laid out like the procedural rig so armor and weapons attach the same way.
            Transform Pv(string n, Transform bone, Vector3 worldPos)
            {
                var t = new GameObject(n).transform;
                t.SetParent(vis, false); t.position = vis.TransformPoint(worldPos); t.rotation = vis.rotation;
                if (bone != null) t.SetParent(bone, true);
                return t;
            }
            Vector3 P(Transform bone, Vector3 fallback) { return bone != null ? vis.InverseTransformPoint(bone.position) : fallback; }
            var neck = B("neck") ?? B("chest");
            var pelvisPos = P(B("hips"), new Vector3(0, 1.0f, 0));
            var torsoPos = Vector3.Lerp(pelvisPos, P(neck, new Vector3(0, 1.55f, 0)), 0.55f); torsoPos.x = 0; torsoPos.z = pelvisPos.z;
            var pel = Pv("Pelvis", B("hips"), pelvisPos);
            var tor = Pv("Torso", B("upperChest") ?? B("chest") ?? B("spine"), torsoPos);
            var hd = Pv("Head", B("head"), P(B("head"), new Vector3(0, 1.6f, 0)) + new Vector3(0, 0.14f, 0));
            var lL = Pv("LegL", B("leftUpperLeg"), P(B("leftUpperLeg"), new Vector3(-0.1f, 0.95f, 0))); var lR = Pv("LegR", B("rightUpperLeg"), P(B("rightUpperLeg"), new Vector3(0.1f, 0.95f, 0)));
            var aL = Pv("ArmL", B("leftUpperArm"), P(B("leftUpperArm"), new Vector3(-0.28f, 1.5f, 0))); var aR = Pv("ArmR", B("rightUpperArm"), P(B("rightUpperArm"), new Vector3(0.28f, 1.5f, 0)));
            var sL = Pv("ShinL", B("leftLowerLeg"), P(B("leftLowerLeg"), new Vector3(-0.1f, 0.52f, 0))); var sR = Pv("ShinR", B("rightLowerLeg"), P(B("rightLowerLeg"), new Vector3(0.1f, 0.52f, 0)));
            var fL = Pv("ForeL", B("leftLowerArm"), P(B("leftLowerArm"), new Vector3(-0.28f, 1.22f, 0))); var fR = Pv("ForeR", B("rightLowerArm"), P(B("rightLowerArm"), new Vector3(0.28f, 1.22f, 0)));
            // the procedural weapon/glove anchors assume the hand hangs 0.30 below the forearm pivot: put the anchors where the hands really are
            // Fit: the armor kit was sized for the procedural rig (shoulders +-0.28, upper arm 0.28, thigh radius 0.095). VRoid bodies are slimmer, so
            // every pivot is scaled to its body part (x/z = girth, y = length). Pieces never cross a joint, so they simply follow their bone when it moves.
            // the pivots follow the heroic build (Physique) so armor still wraps the thicker limbs and the broader chest
            float gc = Physique.Girth("chest", female), dc = Physique.Depth("chest", female), gl = Physique.Girth("leftUpperLeg", female), gs = Physique.Girth("leftLowerLeg", female), ga = Physique.Girth("leftUpperArm", female), gf = Physique.Girth("leftLowerArm", female);
            Fit(tor, 0.80f * gc, 0.88f, 0.80f * dc); Fit(pel, 0.82f, 1f, 0.82f);
            Fit(lL, 0.82f * gl, 0.91f, 0.82f * gl); Fit(lR, 0.82f * gl, 0.91f, 0.82f * gl); Fit(sL, 0.80f * gs, 1.0f, 0.80f * gs); Fit(sR, 0.80f * gs, 1.0f, 0.80f * gs);
            Fit(aL, 0.72f * ga, 0.80f, 0.72f * ga); Fit(aR, 0.72f * ga, 0.80f, 0.72f * ga); Fit(fL, 0.75f * gf, 0.85f, 0.75f * gf); Fit(fR, 0.75f * gf, 0.85f, 0.75f * gf);
            Fit(hd, 1.0f, 1.0f, 1.0f);
            // Palm anchor: halfway between the wrist and the middle-finger knuckle, aligned like the other pivots, so the weapon grip sits in the hand.
            var handB = B("rightHand"); var knuckle = B("rightMiddleProximal");
            Transform palm = null;
            if (handB != null)
            {
                var pw = knuckle != null ? Vector3.Lerp(handB.position, knuckle.position, 0.5f) : handB.position;
                palm = new GameObject("PalmR").transform; palm.SetParent(vis, false); palm.position = pw; palm.rotation = vis.rotation; palm.SetParent(handB, true);
            }
            Attire.Female = female; ArmorTech.Skinned = true;
            int hold = Character.Dress(pel, tor, hd, lL, lR, aL, aR, sL, sR, fL, fR, cls, look, armed, palm, vis,
                                       WeaponKit.BodyScale(hd.position.y - root.transform.position.y));
            int FamOf(int slot) { return Character.Fam(look, slot, cls); }
            Attire.Shells(m, FamOf(1), FamOf(2), female, FamOf(3), FamOf(4));
            Attire.Female = false; ArmorTech.Skinned = false;
            a.RigMount = hold == 2; a.WeaponType = Character.LastWeaponType;
            if (a.WeaponType >= 0) { var wp = WeaponKit.Profile(a.WeaponType); a.TwoHand = wp.TwoHanded; a.GripR = wp.GripR; a.GripL = wp.GripL; }
            if (hold == 2) { a.Rig = Character.LastRig; a.RUpper = B("rightUpperArm"); a.RLower = B("rightLowerArm"); a.RHand = B("rightHand"); }
            if (hold >= 1) GroundAura.Add(root.transform, cls <= 3, look != null && look.Length > 5 ? Mathf.Max(((look[5] >> 4) & 15) - 1, 0) : 0);
            // hair stays visible under the starter headcloths (iket, rattan cap); only real helmets (set 2 and up) hide it
            HairKit.Apply(m.Root.transform, hd, app, look != null && look.Length > 0 && look[0] != 0 && ((look[0] >> 4) & 15) - 1 >= 2, tint);
            a.HasWeapon = armed && (Character.DevWeapon >= 0 || (look != null && look.Length > 5 && look[5] != 0));
            var fingers = new System.Collections.Generic.List<Transform>(); var curls = new System.Collections.Generic.List<float>();
            var isLeft = new System.Collections.Generic.List<bool>(); var groups = new System.Collections.Generic.List<int>();
            foreach (var side in new[] { "right", "left" })
            foreach (var fn in new[] { "IndexProximal", "IndexIntermediate", "IndexDistal", "MiddleProximal", "MiddleIntermediate", "MiddleDistal", "RingProximal", "RingIntermediate", "RingDistal", "LittleProximal", "LittleIntermediate", "LittleDistal", "ThumbMetacarpal", "ThumbProximal", "ThumbDistal" })
            {
                var fb = B(side + fn); if (fb == null) continue;
                isLeft.Add(side == "left");
                groups.Add(fn.StartsWith("Thumb") ? 2 : fn.StartsWith("Index") ? 0 : 1);   // thumb, index, the rest
                fingers.Add(fb); curls.Add(fn.StartsWith("Thumb") ? 25f : fn.EndsWith("Proximal") ? 70f : fn.EndsWith("Intermediate") ? 80f : 50f);
            }
            a.Fingers = fingers.ToArray(); a.CurlDeg = curls.ToArray(); a.IsLeft = isLeft.ToArray(); a.FingerGroup = groups.ToArray();
            a.LUpper = B("leftUpperArm"); a.LLower = B("leftLowerArm"); a.LHand = B("leftHand");
            a.Atlantean = cls <= 3;
            a.CaptureRest();      // every bone is assigned now and nothing has posed them yet
            a.CalibrateHands(B("rightMiddleProximal"), B("rightIndexProximal"), B("rightLittleProximal"), B("leftMiddleProximal"), B("leftIndexProximal"), B("leftLittleProximal"));
            a.CaptureFingers();
            // The weapon keeps its own size: undo the forearm scale on it.
            foreach (var f in new[] { fL, fR }) { var w = f.Find("Weapon"); if (w != null) w.localScale = new Vector3(1f / f.localScale.x, 1f / f.localScale.y, 1f / f.localScale.z); }
            if (me) Art.PointLight(vis, new Vector3(0, 2.4f, 0), new Color(0.75f, 0.95f, 1f), 10f, 0.5f);
            return root;
        }
    }

    /// Unlit VRoid materials follow the day-night cycle by scaling their base colour.
    public sealed class VrmTint : MonoBehaviour
    {
        public readonly System.Collections.Generic.List<Material> Mats = new System.Collections.Generic.List<Material>();
        public readonly System.Collections.Generic.List<Color> Base = new System.Collections.Generic.List<Color>();
        float _last = -1f;
        void Update()
        {
            float k = Mathf.Lerp(0.35f, 1f, DayNight.Day);
            if (Mathf.Abs(k - _last) < 0.004f) return;
            _last = k;
            for (int i = 0; i < Mats.Count; i++) { var c = Base[i]; Mats[i].SetColor("_BaseColor", new Color(c.r * k, c.g * k, c.b * k * 1.02f, c.a)); }
        }
    }
}
