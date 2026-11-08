using UnityEngine;

namespace Lemurian
{
    /// A humanoid built from code instead of an imported model: a bone hierarchy laid out from anthropometric
    /// proportions, skinned limb tubes bound to those bones, and an analytic two-bone IK so a pose can be
    /// authored as "put the hand there" rather than "rotate the upper arm 37 degrees".
    ///
    /// This is the Unity equivalent of a Control Rig: the bones are plain Transforms and the engine skins the
    /// mesh from bone weights, so anything a DCC tool or an engine rig can do to a skeleton can be done here at
    /// runtime. The imported VRM avatars stay the good-looking option; this is for NPCs, crowds and gear that
    /// must exist before any asset does.
    public struct HumanoidDef
    {
        /// Standing height in metres. Every other length is derived from it unless overridden.
        public float Height;
        /// Biacromial width (shoulder to shoulder). 0 = 0.245 * Height.
        public float ShoulderWidth;
        /// Hip width. 0 = 0.155 * Height.
        public float HipWidth;
        /// Per-segment overrides in metres; 0 = the anthropometric fraction of Height.
        public float UpperArm, Forearm, Thigh, Shank;

        public static HumanoidDef Of(float height)
        {
            return new HumanoidDef { Height = height > 0.5f ? height : 1.75f };
        }
    }

    /// The transforms a forged body exposes. Names match the VRM/procedural rigs, so the same gait, armor
    /// pivots and mouth code can attach to a forged character without special cases.
    public sealed class ForgedRig
    {
        public Transform Root, Hips, Spine, Chest, Neck, Head;
        public Transform ArmL, ForeL, HandL, ArmR, ForeR, HandR;
        public Transform ThighL, ShinL, FootL, ThighR, ShinR, FootR;
        public Transform[] Bones;

        public float UpperArmLength, ForearmLength, ThighLength, ShankLength;

        public Transform Find(string name)
        {
            foreach (var b in Bones) if (b != null && b.name == name) return b;
            return null;
        }
    }

    public static class CharacterForge
    {
        // Anthropometric fractions of standing height (Drillis & Contini style segment ratios).
        const float HipsAt = 0.530f, SpineAt = 0.100f, ChestAt = 0.120f, NeckAt = 0.130f, HeadAt = 0.095f;
        const float UpperArmAt = 0.186f, ForearmAt = 0.146f, ThighAt = 0.245f, ShankAt = 0.246f;

        public static ForgedRig BuildBones(HumanoidDef def, Transform parent)
        {
            float h = def.Height > 0.5f ? def.Height : 1.75f;
            float shoulder = def.ShoulderWidth > 0.01f ? def.ShoulderWidth : 0.245f * h;
            float hip = def.HipWidth > 0.01f ? def.HipWidth : 0.155f * h;
            var r = new ForgedRig
            {
                UpperArmLength = def.UpperArm > 0.01f ? def.UpperArm : UpperArmAt * h,
                ForearmLength = def.Forearm > 0.01f ? def.Forearm : ForearmAt * h,
                ThighLength = def.Thigh > 0.01f ? def.Thigh : ThighAt * h,
                ShankLength = def.Shank > 0.01f ? def.Shank : ShankAt * h,
            };

            Transform Bone(string name, Transform p, Vector3 at, Quaternion? rot = null)
            {
                var t = new GameObject(name).transform;
                t.SetParent(p, false);
                t.localPosition = at;
                t.localRotation = rot ?? Quaternion.identity;
                return t;
            }

            var root = new GameObject("Forged").transform;
            if (parent != null) root.SetParent(parent, false);

            r.Root = root;
            r.Hips = Bone("hips", root, new Vector3(0f, HipsAt * h, 0f));
            r.Spine = Bone("spine", r.Hips, new Vector3(0f, SpineAt * h, 0f));
            r.Chest = Bone("chest", r.Spine, new Vector3(0f, ChestAt * h, 0f));
            r.Neck = Bone("neck", r.Chest, new Vector3(0f, NeckAt * h, 0f));
            r.Head = Bone("head", r.Neck, new Vector3(0f, HeadAt * h, 0f));

            for (int side = 0; side < 2; side++)
            {
                float s = side == 0 ? -1f : 1f;   // 0 = left (-x), 1 = right (+x)
                var shoulderAt = new Vector3(s * (shoulder * 0.5f - 0.035f * h), 0.030f * h, 0f);
                var arm = Bone(s < 0 ? "leftUpperArm" : "rightUpperArm", r.Chest, shoulderAt, Quaternion.Euler(0f, 0f, s * 8f));
                var fore = Bone(s < 0 ? "leftLowerArm" : "rightLowerArm", arm, new Vector3(0f, -r.UpperArmLength, 0f));
                var hand = Bone(s < 0 ? "leftHand" : "rightHand", fore, new Vector3(0f, -r.ForearmLength, 0f));

                var thigh = Bone(s < 0 ? "leftUpperLeg" : "rightUpperLeg", r.Hips, new Vector3(s * hip * 0.5f, 0f, 0f));
                var shin = Bone(s < 0 ? "leftLowerLeg" : "rightLowerLeg", thigh, new Vector3(0f, -r.ThighLength, 0f));
                var foot = Bone(s < 0 ? "leftFoot" : "rightFoot", shin, new Vector3(0f, -r.ShankLength, 0f));

                if (s < 0) { r.ArmL = arm; r.ForeL = fore; r.HandL = hand; r.ThighL = thigh; r.ShinL = shin; r.FootL = foot; }
                else { r.ArmR = arm; r.ForeR = fore; r.HandR = hand; r.ThighR = thigh; r.ShinR = shin; r.FootR = foot; }
            }

            r.Bones = new[]
            {
                r.Hips, r.Spine, r.Chest, r.Neck, r.Head,
                r.ArmL, r.ForeL, r.HandL, r.ArmR, r.ForeR, r.HandR,
                r.ThighL, r.ShinL, r.FootL, r.ThighR, r.ShinR, r.FootR,
            };
            return r;
        }

        /// Bones plus a body: rigid pelvis and ribcage, skinned limb tubes whose rings share weight across the
        /// joint (so an elbow folds one surface), and a head. Materials may be null - the caller supplies them.
        public static ForgedRig Build(HumanoidDef def, Transform parent, Material skin, Material cloth)
        {
            var r = BuildBones(def, parent);
            float h = def.Height > 0.5f ? def.Height : 1.75f;
            float shoulder = def.ShoulderWidth > 0.01f ? def.ShoulderWidth : 0.245f * h;
            float hip = def.HipWidth > 0.01f ? def.HipWidth : 0.155f * h;

            Piece(r.Hips, MeshKit.RoundedBox(new Vector3(hip, 0.11f * h, 0.14f * h), 0.02f * h, 3), cloth ?? skin, new Vector3(0f, 0.035f * h, 0f));
            Piece(r.Chest, MeshKit.RoundedBox(new Vector3(shoulder * 0.88f, 0.21f * h, 0.16f * h), 0.025f * h, 3), cloth ?? skin, new Vector3(0f, 0.065f * h, 0f));
            Piece(r.Neck, MeshKit.TaperedCapsule(0.032f * h, 0.030f * h, 0.07f * h, 10, 2), skin, new Vector3(0f, 0.03f * h, 0f));
            Piece(r.Head, MeshKit.TaperedCapsule(0.072f * h, 0.055f * h, 0.20f * h, 14, 4), skin, new Vector3(0f, 0.09f * h, 0f));
            foreach (var hand in new[] { r.HandL, r.HandR })
                Piece(hand, MeshKit.RoundedBox(new Vector3(0.042f * h, 0.085f * h, 0.055f * h), 0.012f * h, 2), skin, new Vector3(0f, -0.04f * h, 0f));
            foreach (var foot in new[] { r.FootL, r.FootR })
                Piece(foot, MeshKit.RoundedBox(new Vector3(0.055f * h, 0.040f * h, 0.135f * h), 0.012f * h, 2), cloth ?? skin, new Vector3(0f, -0.020f * h, 0.045f * h));

            foreach (var leg in new[] { r.ThighL, r.ThighR })
            {
                var shin = leg == r.ThighL ? r.ShinL : r.ShinR;
                SkinKit.Limb(r.Root, leg, shin, SkinKit.Taper(0.052f * h, 0.050f * h, 0.035f * h, r.ThighLength, 0.3f), 0.06f * h, cloth ?? skin, "Thigh");
                SkinKit.Limb(r.Root, shin, shin, SkinKit.Taper(0.033f * h, 0.034f * h, 0.023f * h, r.ShankLength, 0.22f, 0.03f), 0.04f * h, skin, "Shin");
            }
            foreach (var arm in new[] { r.ArmL, r.ArmR })
            {
                var fore = arm == r.ArmL ? r.ForeL : r.ForeR;
                SkinKit.Limb(r.Root, arm, fore, SkinKit.Taper(0.030f * h, 0.031f * h, 0.024f * h, r.UpperArmLength, 0.3f), 0.05f * h, cloth ?? skin, "Sleeve");
                SkinKit.Limb(r.Root, fore, fore, SkinKit.Taper(0.024f * h, 0.025f * h, 0.018f * h, r.ForearmLength, 0.25f, 0.03f), 0.04f * h, skin, "Forearm");
            }
            return r;
        }

        static void Piece(Transform bone, Mesh mesh, Material mat, Vector3 at)
        {
            var go = new GameObject(mesh.name);
            go.transform.SetParent(bone, false);
            go.transform.localPosition = at;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        }

        /// Analytic two-bone IK (upper -> lower -> end). Places the end of the chain at `target` by rotating the
        /// upper and lower bones in the plane that passes through the pole. Returns false when the target is out
        /// of reach (the chain is then stretched straight toward it).
        public static bool TwoBoneIk(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 pole)
        {
            if (upper == null || lower == null) return false;
            Vector3 a = upper.position, b = lower.position;
            float l1 = (b - a).magnitude;
            float l2 = (end != null ? (end.position - b) : (lower.childCount > 0 ? lower.GetChild(0).position - b : Vector3.down)).magnitude;
            if (l1 < 1e-5f || l2 < 1e-5f) return false;

            Vector3 toTarget = target - a;
            float reach = toTarget.magnitude;
            bool inRange = reach <= l1 + l2 - 1e-4f && reach >= Mathf.Abs(l1 - l2) + 1e-4f;
            float d = Mathf.Clamp(reach, Mathf.Abs(l1 - l2) + 1e-4f, l1 + l2 - 1e-4f);
            if (reach < 1e-4f) return false;

            Vector3 dir = toTarget / reach;
            // Bend plane: the target direction and the pole direction define the axis the elbow/knee turns on.
            Vector3 poleDir = pole - a;
            poleDir -= dir * Vector3.Dot(poleDir, dir);
            if (poleDir.sqrMagnitude < 1e-8f) poleDir = Vector3.Cross(dir, Vector3.right);
            if (poleDir.sqrMagnitude < 1e-8f) poleDir = Vector3.Cross(dir, Vector3.up);
            Vector3 axis = Vector3.Cross(dir, poleDir.normalized).normalized;

            // Law of cosines: the angle between the upper bone and the line to the target.
            float cosA = Mathf.Clamp((l1 * l1 + d * d - l2 * l2) / (2f * l1 * d), -1f, 1f);
            float angleA = Mathf.Acos(cosA) * Mathf.Rad2Deg;
            Vector3 upperDir = Quaternion.AngleAxis(angleA, axis) * dir;

            RotateBoneToward(upper, upperDir);
            Vector3 elbow = a + upperDir * l1;
            RotateBoneToward(lower, (a + dir * d - elbow).normalized);
            return inRange;
        }

        static void RotateBoneToward(Transform bone, Vector3 desiredWorldDir)
        {
            Vector3 current = bone.TransformDirection(Vector3.down);   // our bones hang along local -Y
            bone.rotation = Quaternion.FromToRotation(current, desiredWorldDir) * bone.rotation;
        }
    }
}
