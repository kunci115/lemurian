using NUnit.Framework;

namespace Lemurian.Tests
{
    public class HotbarTests
    {
        [Test]
        public void UnarrangedSkillsFillTheBarInServerOrder()
        {
            var s = HotbarLayout.Resolve(new ushort[] { 900, 101, 102 }, "");
            Assert.AreEqual(900, s[0]);
            Assert.AreEqual(101, s[1]);
            Assert.AreEqual(102, s[2]);
            for (int i = 3; i < HotbarLayout.Slots; i++) Assert.AreEqual(0, s[i]);
        }

        [Test]
        public void SavedOrderWinsAndUnknownOrRepeatedIdsAreDropped()
        {
            var s = HotbarLayout.Resolve(new ushort[] { 900, 101, 102, 103 }, "103,555,103,900");
            Assert.AreEqual(103, s[0]);
            Assert.AreEqual(900, s[1]);
            Assert.AreEqual(101, s[2], "skills the saved order forgot take the next free slot");
            Assert.AreEqual(102, s[3]);
            for (int i = 4; i < HotbarLayout.Slots; i++) Assert.AreEqual(0, s[i]);
        }

        [Test]
        public void MovingASkillSwapsWithWhatWasThere()
        {
            var s = HotbarLayout.Resolve(new ushort[] { 900, 101, 102 }, "");
            Assert.IsTrue(HotbarLayout.Assign(s, 5, 900));
            Assert.AreEqual(900, s[5]);
            Assert.AreEqual(0, s[0], "the empty slot it left stays empty");
            Assert.IsTrue(HotbarLayout.Assign(s, 0, 101));
            Assert.AreEqual(101, s[0]);
            Assert.AreEqual(0, s[1], "101 left slot 1, whose empty place follows it");
            Assert.IsTrue(HotbarLayout.Assign(s, 1, 102));
            Assert.AreEqual(102, s[1]);
            Assert.AreEqual(0, s[2]);
            // 102 already in slot 1; putting 900 there hands the displaced skill back to 900's old slot.
            Assert.IsTrue(HotbarLayout.Assign(s, 1, 900));
            Assert.AreEqual(900, s[1]);
            Assert.AreEqual(102, s[5]);
            int n = 0;
            foreach (var id in s) if (id != 0) n++;
            Assert.AreEqual(3, n, "a move never duplicates a skill");
        }

        [Test]
        public void StoreRoundTripsAndSkipsEmptySlots()
        {
            var s = new ushort[HotbarLayout.Slots];
            s[0] = 103; s[4] = 900; s[11] = 102;
            string text = HotbarLayout.Store(s);
            Assert.AreEqual("103,900,102", text);
            var again = HotbarLayout.Resolve(new ushort[] { 102, 103, 900 }, text);
            Assert.AreEqual(103, again[0]);
            Assert.AreEqual(900, again[1]);
            Assert.AreEqual(102, again[2]);
        }

        [Test]
        public void AssignRefusesBadInput()
        {
            var s = new ushort[HotbarLayout.Slots];
            Assert.IsFalse(HotbarLayout.Assign(s, -1, 900));
            Assert.IsFalse(HotbarLayout.Assign(s, HotbarLayout.Slots, 900));
            Assert.IsFalse(HotbarLayout.Assign(s, 0, 0));
            Assert.IsFalse(HotbarLayout.Assign(null, 0, 900));
        }
    }
}
