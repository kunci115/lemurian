// The snapshot buffer is what makes remote bodies glide on a 20 Hz server. These pin the timing rules: interpolate
// between packets, hold before the history starts, extrapolate briefly and then stop, and never blend across a
// teleport.
using NUnit.Framework;
using UnityEngine;

namespace Lemurian.Tests
{
    public class SnapshotTests
    {
        [Test]
        public void AFrameBetweenTwoPacketsReadsTheLineBetweenThem()
        {
            var t = new SnapshotTrack();
            t.Add(0f, Vector3.zero);
            t.Add(0.05f, new Vector3(0.5f, 0f, 0f));
            Vector3 p, v;
            Assert.IsTrue(t.Sample(0.025f, 0.12f, out p, out v));
            Assert.AreEqual(0.25f, p.x, 1e-4f);
            Assert.AreEqual(10f, v.x, 1e-3f);
        }

        [Test]
        public void OnePointIsNotEnoughToInterpolate()
        {
            var t = new SnapshotTrack();
            t.Add(0f, new Vector3(3f, 0f, 4f));
            Vector3 p, v;
            Assert.IsFalse(t.Sample(0.5f, 0.12f, out p, out v));
            Assert.AreEqual(3f, p.x, 1e-4f);
            Assert.AreEqual(0f, v.magnitude, 1e-4f);
        }

        [Test]
        public void BeforeTheOldestSampleTheBodyHoldsStill()
        {
            var t = new SnapshotTrack();
            t.Add(1f, new Vector3(1f, 0f, 0f));
            t.Add(1.05f, new Vector3(2f, 0f, 0f));
            Vector3 p, v;
            Assert.IsTrue(t.Sample(0.5f, 0.12f, out p, out v));
            Assert.AreEqual(1f, p.x, 1e-4f);
        }

        [Test]
        public void PastTheNewestPacketTheBodyGlidesNoFurtherThanTheCap()
        {
            var t = new SnapshotTrack();
            t.Add(0f, Vector3.zero);
            t.Add(0.05f, new Vector3(1f, 0f, 0f));
            Vector3 p, v;
            Assert.IsTrue(t.Sample(0.10f, 0.12f, out p, out v));   // 50 ms of extrapolation at 20 m/s
            Assert.AreEqual(2f, p.x, 1e-3f);
            Assert.IsTrue(t.Sample(1f, 0.12f, out p, out v));      // far past the cap: hold at the capped point
            Assert.AreEqual(1f + 20f * 0.12f, p.x, 1e-3f);
            Assert.AreEqual(0f, v.magnitude, 1e-4f, "the gait must stop once the buffer has run out");
        }

        [Test]
        public void ATeleportDropsTheHistoryInsteadOfSlidingAcrossTheMap()
        {
            var t = new SnapshotTrack();
            t.Add(0f, Vector3.zero);
            t.Add(0.05f, new Vector3(0.5f, 0f, 0f));
            t.Add(0.10f, new Vector3(80f, 0f, 40f));
            Assert.AreEqual(1, t.Count);
            Vector3 p, v;
            Assert.IsFalse(t.Sample(0.10f, 0.12f, out p, out v));
            Assert.AreEqual(80f, p.x, 1e-4f);
        }

        [Test]
        public void RepeatedPacketsForTheSameFrameReplaceTheLastPoint()
        {
            var t = new SnapshotTrack();
            t.Add(1f, Vector3.zero);
            t.Add(1f, new Vector3(2f, 0f, 0f));
            Assert.AreEqual(1, t.Count);
        }
    }
}
