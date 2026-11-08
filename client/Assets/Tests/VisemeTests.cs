// The lip-sync timeline is pure data: these pin the vowel shapes, the stop-consonant closures and the pacing.
using NUnit.Framework;

namespace Lemurian.Tests
{
    public class VisemeTests
    {
        [Test]
        public void IndonesianVowelsMapToFiveShapes()
        {
            Assert.AreEqual(Visemes.A, Visemes.VowelOf('a'));
            Assert.AreEqual(Visemes.I, Visemes.VowelOf('i'));
            Assert.AreEqual(Visemes.U, Visemes.VowelOf('u'));
            Assert.AreEqual(Visemes.E, Visemes.VowelOf('e'));
            Assert.AreEqual(Visemes.O, Visemes.VowelOf('o'));
            Assert.AreEqual(Visemes.A, Visemes.VowelOf('á'));
            Assert.AreEqual(-1, Visemes.VowelOf('m'));
            Assert.AreEqual(-1, Visemes.VowelOf(' '));
        }

        [Test]
        public void LineIsCutAtItsVowelsAndStops()
        {
            var segs = Visemes.Build("mama", 2f);
            Assert.Greater(segs.Count, 3);
            // m closes, a opens, m closes, a open: the first vowel is A and the first consonant is shut.
            Assert.AreEqual(-1, segs[0].Vowel);
            Assert.AreEqual(0f, segs[0].Open, 0.0001f);
            Assert.AreEqual(Visemes.A, segs[1].Vowel);
            Assert.AreEqual(1f, segs[1].Open, 0.0001f);
            Assert.AreEqual(-1, segs[2].Vowel);
            Assert.AreEqual(0f, segs[2].Open, 0.0001f);
        }

        [Test]
        public void TimelineCoversTheSpokenDuration()
        {
            var segs = Visemes.Build("Selamat datang di Kemuning.", 4f);
            Assert.Greater(segs.Count, 10);
            Assert.AreEqual(4f, segs[segs.Count - 1].End, 0.01f);
            int firstVowel = segs.FindIndex(g => g.Vowel >= 0);
            Assert.AreEqual(Visemes.E, segs[firstVowel].Vowel);            // "Se..." starts on E
            Assert.AreEqual(0f, Visemes.Sample(segs, 9f).Open, 0.0001f);  // past the line the mouth rests
        }

        [Test]
        public void DiphthongsGlideInsteadOfHoldingOneVowel()
        {
            var segs = Visemes.Build("ai", 1f);
            Assert.AreEqual(2, segs.Count);
            Assert.AreEqual(Visemes.A, segs[0].Vowel);
            Assert.AreEqual(Visemes.I, segs[1].Vowel);
            Assert.Less(segs[0].End - segs[0].Start, segs[1].End - segs[1].Start);
        }

        [Test]
        public void IAndULiftTheJawBecauseTheirOwnShapesBarelyPartTheLips()
        {
            Assert.AreEqual(0f, VrmFace.JawWeight(0f, 0f, 0f, 0f), 0.0001f);
            Assert.AreEqual(1f, VrmFace.JawWeight(1f, 0f, 0f, 0f), 0.0001f);
            Assert.Greater(VrmFace.JawWeight(0f, 0f, 1f, 0f), VrmFace.JawWeight(0f, 1f, 0f, 0f));   // u drops more than i
            Assert.Greater(VrmFace.JawWeight(0f, 1f, 0f, 0f), 0f);
            Assert.AreEqual(1f, VrmFace.JawWeight(1f, 1f, 0f, 0f), 0.0001f);                          // clamps
        }

        [Test]
        public void EmptyOrSilentTextGivesNoTimeline()
        {
            Assert.AreEqual(0, Visemes.Build("", 2f).Count);
            Assert.IsFalse(Visemes.Build("   ", 2f).Exists(g => g.Vowel >= 0));
            Assert.AreEqual(-1, Visemes.Sample(null, 1f).Vowel);
        }
    }
}
