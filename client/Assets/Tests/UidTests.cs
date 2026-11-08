// Item identity (docs/design/item-instances.md): a worn slot names one bag entry by uid, so two copies of the
// same definition can never be confused by the UI after a reorder or a split.
using Lemurian.Net;
using NUnit.Framework;

namespace Lemurian.Tests
{
    public class UidTests
    {
        static ItemInfo Sword(uint uid)
        {
            return new ItemInfo { Id = 10001, Uid = uid, Name = "Cutlass", Slot = 5 };
        }

        [Test]
        public void AWornSlotResolvesTheRightDuplicateAfterAReorder()
        {
            var s = new GameState();
            s.Items.Add(Sword(7));
            s.Items.Add(Sword(9));
            s.Equipped[5] = 9;
            bool have;
            Assert.AreEqual(9u, s.ItemAt(0, 5, out have).Uid, "the worn slot names its own copy");
            Assert.IsTrue(have);
            s.Items.Reverse();
            Assert.AreEqual(9u, s.ItemAt(0, 5, out have).Uid, "a different bag order changes nothing");
            Assert.AreEqual(9u, s.ItemAt(1, 0, out have).Uid, "bag positions follow the list order");
            Assert.AreEqual(7u, s.ItemAt(1, 1, out have).Uid, "the plain twin is still its own piece");
            Assert.AreEqual(9u, s.UidAt(0, 5), "the wire carries the worn uid, not a definition id");
        }

        [Test]
        public void OnlyTheUidTheServerNamedIsWorn()
        {
            var s = new GameState();
            s.Items.Add(Sword(1));
            s.Items.Add(Sword(2));
            s.Equipped[5] = 2;
            Assert.AreEqual(2u, s.UidAt(0, 5), "the wire sends the worn uid, not a definition id");
            Assert.AreEqual(5, s.FirstWornGear());
            bool have;
            Assert.AreEqual(2u, s.ByUid(2, out have).Uid);
            Assert.IsTrue(have);
            s.ByUid(3, out have);
            Assert.IsFalse(have, "an unknown uid resolves to nothing");
        }
    }
}
