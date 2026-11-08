// The pose sheets: degree drawings and the strips that play them.
using System.Linq;
using Lemurian;
using NUnit.Framework;

namespace Lemurian.Tests
{
    public class PoseTests
    {
        [Test]
        public void EveryClipStartsAtZeroAndEndsAtOne()
        {
            foreach (var name in PoseKit.Names)
            {
                var c = PoseKit.Get(name);
                Assert.NotNull(c, name);
                Assert.Greater(c.Keys.Length, 1, name);
                Assert.AreEqual(0f, c.Keys[0].T, 1e-4f, name);
                Assert.AreEqual(1f, c.Keys[c.Keys.Length - 1].T, 1e-4f, name);
                for (int i = 1; i < c.Keys.Length; i++)
                    Assert.Greater(c.Keys[i].T, c.Keys[i - 1].T, name + " key " + i + " out of order");
                Assert.Greater(c.Duration, 0f, name);
            }
        }

        [Test]
        public void SampleHitsTheStoredKeysExactly()
        {
            foreach (var name in PoseKit.Names)
            {
                var c = PoseKit.Get(name);
                foreach (var k in c.Keys)
                {
                    var s = PoseKit.Sample(c, k.T);
                    Assert.AreEqual(k.P.ArmL, s.ArmL, 1e-3f, name + " armL");
                    Assert.AreEqual(k.P.HeadYaw, s.HeadYaw, 1e-3f, name + " headYaw");
                    Assert.AreEqual(k.P.FistR, s.FistR, 1e-3f, name + " fistR");
                }
            }
        }

        [Test]
        public void SampleClampsOutsideTheStrip()
        {
            var c = PoseKit.Get("cast");
            Assert.AreEqual(c.Keys[0].P.ArmL, PoseKit.Sample(c, -1f).ArmL, 1e-4f);
            Assert.AreEqual(c.Keys[c.Keys.Length - 1].P.ArmL, PoseKit.Sample(c, 2f).ArmL, 1e-4f);
            Assert.AreEqual(PoseKit.Sample(c, 0f).ArmL, PoseKit.Sample(null, 0.5f).ArmL, 1e-4f);
        }

        [Test]
        public void HeadTurnsAreStoredOneDrawPerDirection()
        {
            Assert.AreEqual(90f, PoseKit.Poses["look_left_90"].HeadYaw, 1e-3f);
            Assert.AreEqual(-90f, PoseKit.Poses["look_right_90"].HeadYaw, 1e-3f);
            Assert.AreEqual(90f, PoseKit.Sample(PoseKit.Get("look_left"), 0.5f).HeadYaw, 1e-3f);
            Assert.AreEqual(-90f, PoseKit.Sample(PoseKit.Get("look_right"), 0.5f).HeadYaw, 1e-3f);
        }

        [Test]
        public void FistOpensAndClosesThroughStoredTransitions()
        {
            var c = PoseKit.Get("fist_check");
            Assert.AreEqual(0f, PoseKit.Sample(c, 0f).FistR, 1e-3f);
            Assert.AreEqual(1f, PoseKit.Sample(c, 0.5f).FistR, 1e-3f);
            Assert.AreEqual(0f, PoseKit.Sample(c, 0.85f).FistR, 1e-3f);
            // Between the keys the fist is part-way: the transition is sampled, not snapped.
            float mid = PoseKit.Sample(c, 0.15f).FistR;
            Assert.Greater(mid, 0f);
            Assert.Less(mid, 1f);
            Assert.AreEqual(PoseKit.Sample(c, 0.15f).FistL, mid, 1e-4f);
        }

        [Test]
        public void EverySkillDrawingExists()
        {
            // Base jobs 1-3 (three skills each) and specialist classes 1xxx-6xxx.
            foreach (int job in new[] { 1, 2, 3 })
                for (int n = 1; n <= 6; n++)
                    Assert.NotNull(PoseKit.ForSkill(job * 100 + n), "skill " + (job * 100 + n));
            for (int cls = 1; cls <= 6; cls++)
                for (int n = 1; n <= 6; n++)
                    Assert.NotNull(PoseKit.ForSkill(cls * 1000 + n), "skill " + (cls * 1000 + n));
            Assert.NotNull(PoseKit.ForSkill(0));
            Assert.NotNull(PoseKit.ForSkill(-5));
        }

        [Test]
        public void SkillsOfOneJobShareADrawing()
        {
            for (int n = 1; n <= 6; n++)
            {
                Assert.AreSame(PoseKit.ForSkill(100 + n), PoseKit.ForSkill(101), "Blade " + n);
                Assert.AreSame(PoseKit.ForSkill(200 + n), PoseKit.ForSkill(201), "Bolt " + n);
                Assert.AreSame(PoseKit.ForSkill(300 + n), PoseKit.ForSkill(301), "Weave " + n);
            }
            Assert.AreSame(PoseKit.Get("cast"), PoseKit.ForSkill(301));
            Assert.AreSame(PoseKit.Get("attack_heavy"), PoseKit.ForSkill(4001));
            Assert.AreSame(PoseKit.Get("attack_shoot"), PoseKit.ForSkill(1007));
        }

        [Test]
        public void KnifeStabCoilsBackThenDrivesIn()
        {
            var c = PoseKit.Get("attack_stab");
            Assert.NotNull(c);
            Assert.Less(PoseKit.Sample(c, 0.22f).Step, 0f, "coil: weight pulls back");
            Assert.Greater(PoseKit.Sample(c, 0.42f).Step, 0.1f, "stab: the body steps in behind the point");
            Assert.Greater(PoseKit.Sample(c, 0.42f).SpinePitch, PoseKit.Sample(c, 0f).SpinePitch, "stab: the trunk leans into it");
        }

        [Test]
        public void LerpMovesEveryChannel()
        {
            var a = PoseKit.Poses["stand"];
            var b = PoseKit.Poses["thrust"];
            var m = Pose.Lerp(a, b, 0.5f);
            Assert.AreEqual((a.ArmL + b.ArmL) * 0.5f, m.ArmL, 1e-3f);
            Assert.AreEqual((a.FistL + b.FistL) * 0.5f, m.FistL, 1e-3f);
            Assert.AreEqual((a.Step + b.Step) * 0.5f, m.Step, 1e-3f);
            Assert.AreEqual((a.HeadYaw + b.HeadYaw) * 0.5f, m.HeadYaw, 1e-3f);
        }

        [Test]
        public void CastDrawsTheWholeBody()
        {
            // The old cast was arms only; the sheet must move the spine, legs and hands too.
            var gather = PoseKit.Poses["gather_high"];
            Assert.Less(gather.ArmL, -90f);
            Assert.AreEqual(gather.ArmL, gather.ArmR, 1e-3f);
            Assert.AreNotEqual(0f, gather.SpinePitch);
            Assert.AreNotEqual(0f, gather.WristPitchL);
            var strike = PoseKit.Poses["strike_low"];
            Assert.AreNotEqual(0f, strike.SpineYaw);
            Assert.AreNotEqual(0f, strike.Step);
            var windup = PoseKit.Poses["windup_high"];
            Assert.AreNotEqual(0f, windup.KneeL);
            Assert.AreNotEqual(0f, windup.KneeR);
        }
    }
}
