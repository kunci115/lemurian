// The weapon table: one profile per class, the hand-pivot reach limit, the stow mounts and the pose mask.
using Lemurian;
using NUnit.Framework;
using UnityEngine;

namespace Lemurian.Tests
{
    public class WeaponKitTests
    {
        [Test]
        public void EveryClassHasAProfileWithItsOwnType()
        {
            for (int wt = 0; wt <= 7; wt++)
            {
                var p = WeaponKit.Profile(wt);
                Assert.NotNull(p, "type " + wt);
                Assert.AreEqual(wt, p.Type, "type " + wt);
            }
            Assert.AreEqual(WeaponKit.Profile(7), WeaponKit.Profile(99), "out-of-range types clamp to the last profile");
        }

        [Test]
        public void OnlyTheKnifeAndTheSwordAreCarriedInOneHand()
        {
            for (int wt = 0; wt <= 7; wt++)
            {
                bool oneHand = wt == 0 || wt == 1;
                Assert.AreEqual(oneHand, !WeaponKit.Profile(wt).TwoHanded, "type " + wt);
            }
        }

        [Test]
        public void TheBowIsTheOnlyLeftHandedWeapon()
        {
            for (int wt = 0; wt <= 7; wt++)
                Assert.AreEqual(wt == 2, WeaponKit.Profile(wt).PrimaryL, "type " + wt);
        }

        [Test]
        public void EveryAttackClipIsAStoredStrip()
        {
            for (int wt = 0; wt <= 7; wt++)
            {
                string clip = WeaponKit.Profile(wt).AttackClip;
                Assert.NotNull(PoseKit.Get(clip), "type " + wt + " names a missing clip: " + clip);
                Assert.IsTrue(clip.StartsWith("attack_"), clip);
            }
        }

        [Test]
        public void RestPoseIsTheProfilesOwnCarry()
        {
            for (int wt = 0; wt <= 7; wt++)
            {
                WeaponKit.RestPose(wt, out var pos, out var euler);
                var p = WeaponKit.Profile(wt);
                Assert.AreEqual(p.RestPos, pos, "type " + wt);
                Assert.AreEqual(p.RestEuler, euler, "type " + wt);
            }
        }

        [Test]
        public void GripModeSplitsHiltShaftAndHangingCarries()
        {
            Assert.AreEqual(0, WeaponKit.GripMode(0));   // knife: hilt at the chest
            Assert.AreEqual(2, WeaponKit.GripMode(1));   // sword: hanging carry, the blade lies along the arm
            Assert.AreEqual(0, WeaponKit.GripMode(2));
            Assert.AreEqual(0, WeaponKit.GripMode(3));
            Assert.AreEqual(1, WeaponKit.GripMode(4));   // mace, staff, spear and the relic: mixed shaft carry
            Assert.AreEqual(1, WeaponKit.GripMode(5));
            Assert.AreEqual(1, WeaponKit.GripMode(6));
            Assert.AreEqual(1, WeaponKit.GripMode(7));
        }

        [Test]
        public void ReachClampKeepsTheSolveAwayFromBothSingularities()
        {
            const float upper = 0.28f, lower = 0.30f;
            float full = (upper + lower) * 0.995f;
            Assert.AreEqual(0.05f, ActorAnim.ReachClamp(0f, upper, lower), 1e-5f, "never inside the shoulder");
            Assert.AreEqual(0.05f, ActorAnim.ReachClamp(-3f, upper, lower), 1e-5f);
            Assert.AreEqual(full, ActorAnim.ReachClamp(10f, upper, lower), 1e-5f, "never past near-full extension");
            Assert.AreEqual(0.4f, ActorAnim.ReachClamp(0.4f, upper, lower), 1e-5f, "an in-range target is left alone");
        }

        [Test]
        public void BodyScaleSizesTheSocketToTheBodyWithinABand()
        {
            Assert.AreEqual(1f, WeaponKit.BodyScale(1.7f), 1e-4f);
            Assert.AreEqual(1.15f, WeaponKit.BodyScale(2.4f), 1e-4f, "a giant gets a capped weapon");
            Assert.AreEqual(0.85f, WeaponKit.BodyScale(0.9f), 1e-4f, "a small body gets a floored weapon");
            float mid = WeaponKit.BodyScale(1.87f);
            Assert.Greater(mid, 1f);
            Assert.Less(mid, 1.15f);
        }

        [Test]
        public void OpenSocketReusesItsAnchor()
        {
            var bone = new GameObject("RightHand").transform;
            try
            {
                var a = WeaponKit.OpenSocket(bone, "Socket_Weapon_R", Vector3.zero, Vector3.zero, 1f);
                var b = WeaponKit.OpenSocket(bone, "Socket_Weapon_R", new Vector3(0f, -0.3f, 0.02f), new Vector3(10f, 0f, 0f), 1.1f);
                Assert.AreSame(a, b, "a rebuilt body must not stack sockets");
                Assert.AreEqual(1, bone.childCount);
                Assert.AreEqual(new Vector3(0f, -0.3f, 0.02f), b.localPosition);
                Assert.AreEqual(Vector3.one * 1.1f, b.localScale);
            }
            finally { Object.DestroyImmediate(bone.gameObject); }
        }

        [Test]
        public void SheathSocketPicksTheMountTheProfileNames()
        {
            var torso = new GameObject("Torso").transform;
            var pelvis = new GameObject("Pelvis").transform;
            try
            {
                var knife = WeaponKit.SheathSocket(WeaponKit.Profile(0), torso, pelvis);
                Assert.AreEqual("Socket_Sheath_Hip", knife.name, "a knife stows at the hip");
                Assert.AreEqual(pelvis, knife.parent);

                var sword = WeaponKit.SheathSocket(WeaponKit.Profile(1), torso, pelvis);
                Assert.AreEqual("Socket_Sheath_Back", sword.name, "a sword stows across the back");
                Assert.AreEqual(torso, sword.parent);

                Assert.IsNull(WeaponKit.SheathSocket(null, torso, pelvis));
            }
            finally
            {
                Object.DestroyImmediate(torso.gameObject);
                Object.DestroyImmediate(pelvis.gameObject);
            }
        }

        [Test]
        public void BlendMaskKeepsTheLegsAndTakesArmsAndHead()
        {
            var gait = new Pose { HipL = 20f, HipR = -20f, KneeL = 30f, ArmL = 10f, ArmR = -10f, ElbowL = -40f, SpinePitch = 5f, HeadYaw = 4f, FistL = 0.2f, Crouch = 0.1f, Step = 0.2f };
            var action = new Pose { HipL = -30f, HipR = 30f, KneeL = 60f, ArmL = -140f, ArmR = -130f, ElbowL = -10f, SpinePitch = 25f, HeadYaw = 40f, FistL = 1f, Crouch = 0.5f, Step = 0.6f };

            var p = Pose.BlendMask(gait, action, 1f, 1f, 1f);
            Assert.AreEqual(-140f, p.ArmL, 1e-4f);
            Assert.AreEqual(25f, p.SpinePitch, 1e-4f);
            Assert.AreEqual(40f, p.HeadYaw, 1e-4f);
            Assert.AreEqual(20f, p.HipL, 1e-4f, "the legs stay with the gait");
            Assert.AreEqual(30f, p.KneeL, 1e-4f);
            Assert.AreEqual(0.1f, p.Crouch, 1e-4f, "the ground offsets stay with the gait");

            var upper = Pose.BlendMask(gait, action, 0f, 1f, 1f);
            Assert.AreEqual(5f, upper.SpinePitch, 1e-4f, "trunk weight 0 keeps the lean");
            Assert.AreEqual(-140f, upper.ArmL, 1e-4f, "the arms still follow the action");
            Assert.AreEqual(1f, upper.FistL, 1e-4f);
        }
    }
}
