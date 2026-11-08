// The creator's hair list is offset by one from the stored byte (0 = the model's own hair): these pin that mapping so
// a saved appearance cannot silently shift to a different cut when the list is edited.
using NUnit.Framework;

namespace Lemurian.Tests
{
    public class AppearanceTests
    {
        [Test]
        public void CreatorListPutsOwnHairAtZeroAndKeepsTheSixCutsInOrder()
        {
            Assert.AreEqual(7, Appearance.HairStyleChoices.Length);
            Assert.AreEqual("Own", Appearance.HairStyleChoices[0]);
            for (int i = 0; i < Appearance.HairStyleNames.Length; i++)
                Assert.AreEqual(Appearance.HairStyleNames[i], Appearance.HairStyleChoices[i + 1],
                    "creator choice " + (i + 1) + " must be stored as hair style " + (i + 1));
        }

        [Test]
        public void NormaliseKeepsTheHairStyleByte()
        {
            // Style 0 means "the model's own"; Normalise must not rewrite it to Cropped.
            var app = Appearance.Normalise(new byte[] { 1, 4, 5, 3, 3, 3, 0 });
            Assert.AreEqual(0, app[Appearance.HairStyle]);
            Assert.AreEqual(1, app[Appearance.Gender]);
        }

        [Test]
        public void AnOldSixByteAppearanceGetsOwnHairRatherThanACut()
        {
            var app = Appearance.Normalise(new byte[] { 0, 4, 1, 6, 3, 3 });
            Assert.AreEqual(7, app.Length);
            Assert.AreEqual(0, app[Appearance.HairStyle]);
        }

        [Test]
        public void AllZeroIsTheDefaultLook()
        {
            Assert.IsTrue(Appearance.IsDefault(new byte[7]));
            Assert.IsTrue(Appearance.IsDefault(null));
            Assert.IsFalse(Appearance.IsDefault(new byte[] { 0, 0, 0, 0, 0, 0, 1 }));
        }
    }
}
