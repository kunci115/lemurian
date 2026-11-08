// The bag tooltip compares a candidate piece with what is worn: these pin the wording of the delta line.
using Lemurian.Net;
using NUnit.Framework;

namespace Lemurian.Tests
{
    public class TooltipTests
    {
        static ItemInfo Gear(string name, int hp, int dmg, int def)
        {
            return new ItemInfo { Name = name, Slot = 4, Hp = (ushort)hp, Dmg = (ushort)dmg, Def = (ushort)def };
        }

        [Test]
        public void DeltaShowsOnlyChangedStats()
        {
            Assert.AreEqual("+12 HP   +3 DMG", Hud.CompareDelta(Gear("new", 40, 10, 6), Gear("old", 28, 7, 6)));
        }

        [Test]
        public void DeltaMarksLossesWithASign()
        {
            Assert.AreEqual("-4 DEF", Hud.CompareDelta(Gear("new", 20, 5, 2), Gear("old", 20, 5, 6)));
        }

        [Test]
        public void AttuneCostsUseTheServersTierNotTheItemLevel()
        {
            // Story gear can be level 30 and still a tier-1 set (Long Sight Sigil). The server sends its tier.
            var rules = new AttuneRules();
            rules.Grains[1] = 1; rules.Fees[1] = 50;
            var sigil = new ItemInfo { Name = "Long Sight Sigil", Slot = 9, Level = 30, Tier = 1 };
            Assert.AreEqual(1, GameState.AttuneTier(sigil));
            Assert.AreEqual(1, GameState.AttuneGrains(rules, sigil, 1));
            Assert.AreEqual(63u, GameState.AttuneFee(rules, sigil, 1));
        }

        [Test]
        public void DragTargetsMatchTheEquipmentSheet()
        {
            for (byte slot = 0; slot <= 6; slot++)
            {
                Assert.IsTrue(Hud.ItemFitsSlot(slot, slot), "slot " + slot + " should take its own piece");
                Assert.IsFalse(Hud.ItemFitsSlot(slot, slot == 0 ? 1 : 0), "slot " + slot + " took a piece meant elsewhere");
            }
            Assert.IsTrue(Hud.ItemFitsSlot(7, 7));
            Assert.IsTrue(Hud.ItemFitsSlot(7, 8));
            Assert.IsFalse(Hud.ItemFitsSlot(7, 9));
            Assert.IsTrue(Hud.ItemFitsSlot(9, 9));
            Assert.IsTrue(Hud.ItemFitsSlot(9, 10));
            Assert.IsFalse(Hud.ItemFitsSlot(9, 7));
            Assert.IsFalse(Hud.ItemFitsSlot(255, 0));
            Assert.IsFalse(Hud.ItemFitsSlot(0, -1));
            Assert.IsFalse(Hud.ItemFitsSlot(0, 11));
        }

        [Test]
        public void DeltaIsEmptyWhenThePieceIsNoBetter()
        {
            Assert.AreEqual("", Hud.CompareDelta(Gear("same", 30, 8, 4), Gear("worn", 30, 8, 4)));
        }
    }
}
