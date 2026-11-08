using Lemurian.Net;
using NUnit.Framework;
using System.Collections.Generic;
using UnityEngine;

namespace Lemurian.Tests
{
    /// The bag icon is the only place a player learns which kingdom a piece came from, so every gear family must
    /// draw a different image. Six silhouette rows are shared on purpose; the twenty palettes are not.
    public class ItemIconsTests
    {
        static ItemInfo Chest(int family)
        {
            return new ItemInfo
            {
                Id = 10000u + (uint)family * 100u + 1u,   // gear::item_id(family, SLOT_UPPER)
                Name = "Test Cuirass",
                Desc = "",
                Count = 1,
                Slot = 1,
                Level = 1,
                Tier = 0,
            };
        }

        static ulong Hash(Texture2D t)
        {
            ulong h = 1469598103934665603UL;
            var px = t.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                h ^= px[i].r; h *= 1099511628211UL;
                h ^= px[i].g; h *= 1099511628211UL;
                h ^= px[i].b; h *= 1099511628211UL;
                h ^= px[i].a; h *= 1099511628211UL;
            }
            return h;
        }

        [Test]
        public void EveryGearFamilyHasItsOwnIcon()
        {
            var seen = new Dictionary<ulong, int>();
            for (int family = 0; family < 20; family++)
            {
                var t = ItemIcons.For(Chest(family));
                Assert.AreEqual(64, t.width);
                Assert.AreEqual(64, t.height);
                int opaque = 0;
                foreach (var p in t.GetPixels32()) if (p.a > 0) opaque++;
                Assert.Greater(opaque, 200, "family " + family + " drew almost nothing");
                ulong h = Hash(t);
                int other;
                if (seen.TryGetValue(h, out other)) Assert.Fail("families " + family + " and " + other + " share one icon");
                seen[h] = family;
            }
        }

        [Test]
        public void EverySlotDrawsAndGearIsNotConfusedWithLoot()
        {
            for (byte slot = 0; slot <= 10; slot++)
            {
                var it = Chest(3);
                it.Slot = slot;
                var gear = ItemIcons.For(it);
                var junk = Chest(3);
                junk.Id = 9400; junk.Slot = 255; junk.QuestItem = false; junk.Sell = 5;
                Assert.AreNotEqual(Hash(gear), Hash(ItemIcons.For(junk)), "slot " + slot + " fell through to the loot icon");
            }
        }
    }
}
