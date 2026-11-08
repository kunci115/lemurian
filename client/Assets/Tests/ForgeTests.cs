// The forged rig is pure math: proportions from the definition, an analytic two-bone solve, and skin weights that
// Unity can bind. These pin the numbers that make a code-built character usable without an imported model.
using NUnit.Framework;
using UnityEngine;

namespace Lemurian.Tests
{
    public class ForgeTests
    {
        static ForgedRig Build(float height)
        {
            return CharacterForge.BuildBones(HumanoidDef.Of(height), null);
        }

        static void Cleanup(ForgedRig r)
        {
            if (r != null && r.Root != null) Object.DestroyImmediate(r.Root.gameObject);
        }

        [Test]
        public void BonesFollowTheHumanProportionsOfTheHeight()
        {
            var r = Build(1.8f);
            try
            {
                Assert.AreEqual(0.53f * 1.8f, r.Hips.position.y, 1e-3f);
                Assert.AreEqual(0.186f * 1.8f, r.UpperArmLength, 1e-4f);
                Assert.AreEqual(0.245f * 1.8f, r.ThighLength, 1e-4f);
                // the hips sit one thigh plus one shank plus an ankle above the ground, so the figure stands at
                // its stated height with both feet on the floor rather than buried or floating
                float ankle = r.FootL.position.y;
                Assert.AreEqual(r.Hips.position.y - r.ThighLength - r.ShankLength, ankle, 1e-3f);
                Assert.Greater(ankle, 0.02f * 1.8f);
                Assert.Less(ankle, 0.08f * 1.8f);
            }
            finally { Cleanup(r); }
        }

        [Test]
        public void OverridesReplaceTheDerivedLengths()
        {
            var def = HumanoidDef.Of(1.8f);
            def.Thigh = 0.50f;
            var r = CharacterForge.BuildBones(def, null);
            try
            {
                Assert.AreEqual(0.50f, r.ThighLength, 1e-4f);
                Assert.AreEqual(r.ThighL.position.y - 0.50f, r.ShinL.position.y, 1e-4f);
            }
            finally { Cleanup(r); }
        }

        [Test]
        public void EveryBoneHangsOffTheRoot()
        {
            var r = Build(1.7f);
            try
            {
                foreach (var b in r.Bones) Assert.AreSame(r.Root, b.root, b.name);
                Assert.AreSame(r.Chest, r.ArmL.parent);
                Assert.AreSame(r.ShinL, r.FootL.parent);
            }
            finally { Cleanup(r); }
        }

        [Test]
        public void TwoBoneIkPutsTheHandOnTheTarget()
        {
            var r = Build(1.8f);
            try
            {
                var target = new Vector3(-0.30f, 1.20f, 0.35f);
                Assert.IsTrue(CharacterForge.TwoBoneIk(r.ArmL, r.ForeL, r.HandL, target, new Vector3(-0.6f, 1.2f, -0.4f)));
                Assert.AreEqual(0f, (r.HandL.position - target).magnitude, 0.01f);
            }
            finally { Cleanup(r); }
        }

        [Test]
        public void AnUnreachableTargetStretchesTheChainWithoutBreakingTheJoints()
        {
            var r = Build(1.8f);
            try
            {
                var target = new Vector3(0f, 0f, 20f);
                Assert.IsFalse(CharacterForge.TwoBoneIk(r.ArmL, r.ForeL, r.HandL, target, Vector3.up * 2f));
                float l1 = r.UpperArmLength, l2 = r.ForearmLength;
                float fromShoulder = (r.HandL.position - r.ArmL.position).magnitude;
                Assert.AreEqual(l1 + l2, fromShoulder, 0.01f);
            }
            finally { Cleanup(r); }
        }

        [Test]
        public void TheKneeBendsTowardThePole()
        {
            var r = Build(1.8f);
            try
            {
                var target = new Vector3(-0.10f, 0.55f, 0.30f);
                var pole = new Vector3(-0.10f, 0.9f, 0.9f);   // in front of the hip
                CharacterForge.TwoBoneIk(r.ThighL, r.ShinL, r.FootL, target, pole);
                Vector3 hip = r.ThighL.position, knee = r.ShinL.position;
                Vector3 hipToTarget = (target - hip).normalized;
                Vector3 hipToKnee = (knee - hip).normalized;
                Vector3 poleDir = (pole - hip) - hipToTarget * Vector3.Dot(pole - hip, hipToTarget);
                Assert.Greater(Vector3.Dot(hipToKnee - hipToTarget, poleDir.normalized), 0f);
            }
            finally { Cleanup(r); }
        }

        [Test]
        public void TheBuiltBodyIsSkinnedWithWeightsThatSumToOne()
        {
            var r = CharacterForge.Build(HumanoidDef.Of(1.75f), null, null, null);
            try
            {
                var skins = r.Root.GetComponentsInChildren<SkinnedMeshRenderer>();
                Assert.GreaterOrEqual(skins.Length, 4);
                foreach (var s in skins)
                {
                    Assert.Greater(s.sharedMesh.vertexCount, 0);
                    // an unwritten weight array is empty, which silently pins every vertex to the first bone
                    Assert.AreEqual(s.sharedMesh.vertexCount, s.sharedMesh.boneWeights.Length, s.name);
                    bool blended = false;
                    foreach (var w in s.sharedMesh.boneWeights)
                    {
                        float sum = w.weight0 + w.weight1 + w.weight2 + w.weight3;
                        Assert.AreEqual(1f, sum, 0.001f);
                        if (w.weight1 > 0.05f) blended = true;
                    }
                    // limb tubes cross their joint, so at least one ring is shared by both bones
                    if (s.name.EndsWith("Skin")) Assert.IsTrue(blended, s.name);
                }
            }
            finally { Cleanup(r); }
        }
    }
}
