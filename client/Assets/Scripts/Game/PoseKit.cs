using System.Collections.Generic;
using UnityEngine;

namespace Lemurian
{
    /// A whole body written as joint degrees, the way a keyframe sheet for a comic is drawn: every limb at
    /// an angle, every hand open or closed, and a short list of those drawings per action. The animator samples
    /// a clip, blends it over the gait, and the same table drives players, NPCs and mobs.
    ///
    /// Axes are the character's own: pitch turns about +X (negative raises a limb forward/up), yaw about +Y
    /// (positive turns toward the character's left), roll about +Z (positive swings a hanging arm to its right).
    /// Angles are degrees; the hand and body offsets are metres. Joints not listed stay at their rest pose, so
    /// a skill only has to state the bones that move.
    public struct Pose
    {
        // trunk
        public float SpinePitch, SpineYaw, SpineRoll;     // chest pivot: lean, twist, side bend
        // neck
        public float HeadPitch, HeadYaw, HeadRoll;        // positive pitch = look down, positive yaw = look left
        // shoulders and elbows
        public float ArmL, ArmR;                          // upper arm pitch (negative = raised forward/up)
        public float ArmYawL, ArmYawR;                    // upper arm yaw across the chest
        public float ArmRollL, ArmRollR;                  // upper arm roll out to the side (- left arm out, + right arm out)
        public float ElbowL, ElbowR;                      // elbow flexion (negative = forearm folds forward)
        // wrists
        public float WristPitchL, WristPitchR, WristYawL, WristYawR, WristRollL, WristRollR;
        // hips, knees, ankles
        public float HipL, HipR;                          // thigh pitch (negative = knee forward)
        public float HipYawL, HipYawR, HipRollL, HipRollR;
        public float KneeL, KneeR;                        // knee flexion (positive = shin folds back)
        public float AnkleL, AnkleR;
        // hands
        public float FistL, FistR;                        // 0 = open palm, 1 = closed fist; the per-joint degrees live in CurlDeg
        // the whole body
        public float Crouch, Step, BodyYaw;               // metres down, metres forward, degrees turned

        public static Pose Lerp(Pose a, Pose b, float t)
        {
            var p = new Pose
            {
                SpinePitch = Mathf.Lerp(a.SpinePitch, b.SpinePitch, t), SpineYaw = Mathf.Lerp(a.SpineYaw, b.SpineYaw, t), SpineRoll = Mathf.Lerp(a.SpineRoll, b.SpineRoll, t),
                HeadPitch = Mathf.Lerp(a.HeadPitch, b.HeadPitch, t), HeadYaw = Mathf.Lerp(a.HeadYaw, b.HeadYaw, t), HeadRoll = Mathf.Lerp(a.HeadRoll, b.HeadRoll, t),
                ArmL = Mathf.Lerp(a.ArmL, b.ArmL, t), ArmR = Mathf.Lerp(a.ArmR, b.ArmR, t),
                ArmYawL = Mathf.Lerp(a.ArmYawL, b.ArmYawL, t), ArmYawR = Mathf.Lerp(a.ArmYawR, b.ArmYawR, t),
                ArmRollL = Mathf.Lerp(a.ArmRollL, b.ArmRollL, t), ArmRollR = Mathf.Lerp(a.ArmRollR, b.ArmRollR, t),
                ElbowL = Mathf.Lerp(a.ElbowL, b.ElbowL, t), ElbowR = Mathf.Lerp(a.ElbowR, b.ElbowR, t),
                WristPitchL = Mathf.Lerp(a.WristPitchL, b.WristPitchL, t), WristPitchR = Mathf.Lerp(a.WristPitchR, b.WristPitchR, t),
                WristYawL = Mathf.Lerp(a.WristYawL, b.WristYawL, t), WristYawR = Mathf.Lerp(a.WristYawR, b.WristYawR, t),
                WristRollL = Mathf.Lerp(a.WristRollL, b.WristRollL, t), WristRollR = Mathf.Lerp(a.WristRollR, b.WristRollR, t),
                HipL = Mathf.Lerp(a.HipL, b.HipL, t), HipR = Mathf.Lerp(a.HipR, b.HipR, t),
                HipYawL = Mathf.Lerp(a.HipYawL, b.HipYawL, t), HipYawR = Mathf.Lerp(a.HipYawR, b.HipYawR, t),
                HipRollL = Mathf.Lerp(a.HipRollL, b.HipRollL, t), HipRollR = Mathf.Lerp(a.HipRollR, b.HipRollR, t),
                KneeL = Mathf.Lerp(a.KneeL, b.KneeL, t), KneeR = Mathf.Lerp(a.KneeR, b.KneeR, t),
                AnkleL = Mathf.Lerp(a.AnkleL, b.AnkleL, t), AnkleR = Mathf.Lerp(a.AnkleR, b.AnkleR, t),
                FistL = Mathf.Lerp(a.FistL, b.FistL, t), FistR = Mathf.Lerp(a.FistR, b.FistR, t),
                Crouch = Mathf.Lerp(a.Crouch, b.Crouch, t), Step = Mathf.Lerp(a.Step, b.Step, t), BodyYaw = Mathf.Lerp(a.BodyYaw, b.BodyYaw, t),
            };
            return p;
        }

        /// Blends an action drawing over a base one per body region: the legs and body offsets always stay
        /// with the base (gait), while the trunk, the arms and the head can each follow the action by its own
        /// weight. A cast that only moves arms and head therefore keeps its feet on the ground plane.
        public static Pose BlendMask(Pose gait, Pose action, float trunk, float arms, float head)
        {
            var p = gait;
            p.SpinePitch = Mathf.Lerp(gait.SpinePitch, action.SpinePitch, trunk);
            p.SpineYaw = Mathf.Lerp(gait.SpineYaw, action.SpineYaw, trunk);
            p.SpineRoll = Mathf.Lerp(gait.SpineRoll, action.SpineRoll, trunk);
            p.ArmL = Mathf.Lerp(gait.ArmL, action.ArmL, arms); p.ArmR = Mathf.Lerp(gait.ArmR, action.ArmR, arms);
            p.ArmYawL = Mathf.Lerp(gait.ArmYawL, action.ArmYawL, arms); p.ArmYawR = Mathf.Lerp(gait.ArmYawR, action.ArmYawR, arms);
            p.ArmRollL = Mathf.Lerp(gait.ArmRollL, action.ArmRollL, arms); p.ArmRollR = Mathf.Lerp(gait.ArmRollR, action.ArmRollR, arms);
            p.ElbowL = Mathf.Lerp(gait.ElbowL, action.ElbowL, arms); p.ElbowR = Mathf.Lerp(gait.ElbowR, action.ElbowR, arms);
            p.WristPitchL = Mathf.Lerp(gait.WristPitchL, action.WristPitchL, arms); p.WristPitchR = Mathf.Lerp(gait.WristPitchR, action.WristPitchR, arms);
            p.WristYawL = Mathf.Lerp(gait.WristYawL, action.WristYawL, arms); p.WristYawR = Mathf.Lerp(gait.WristYawR, action.WristYawR, arms);
            p.WristRollL = Mathf.Lerp(gait.WristRollL, action.WristRollL, arms); p.WristRollR = Mathf.Lerp(gait.WristRollR, action.WristRollR, arms);
            p.FistL = Mathf.Lerp(gait.FistL, action.FistL, arms); p.FistR = Mathf.Lerp(gait.FistR, action.FistR, arms);
            p.HeadPitch = Mathf.Lerp(gait.HeadPitch, action.HeadPitch, head);
            p.HeadYaw = Mathf.Lerp(gait.HeadYaw, action.HeadYaw, head);
            p.HeadRoll = Mathf.Lerp(gait.HeadRoll, action.HeadRoll, head);
            return p;
        }
    }

    public struct PoseKey
    {
        public float T;    // 0..1 through the clip
        public Pose P;
    }

    /// One action as a strip of drawings. `Duration` is how long it plays; a looping clip (wave, idle sway)
    /// wraps instead of clearing. Blending between keys is smoothstep, so every stored transition eases in and out.
    public sealed class PoseClip
    {
        public string Name;
        public float Duration;   // seconds
        public bool Loop;
        public PoseKey[] Keys;
    }

    public static class PoseKit
    {
        /// The collected drawings. Each entry is a full degree table other clips and code can reuse.
        public static readonly Dictionary<string, Pose> Poses = BuildPoses();

        static readonly Dictionary<string, PoseClip> Clips = BuildClips();

        static Pose P_() { return new Pose(); }

        static Pose Arms(float l, float r, float elbowL = 0f, float elbowR = 0f, float rollL = 0f, float rollR = 0f)
        {
            return new Pose { ArmL = l, ArmR = r, ElbowL = elbowL, ElbowR = elbowR, ArmRollL = rollL, ArmRollR = rollR };
        }

        static Pose With(Pose p, float spinePitch = 0f, float headPitch = 0f, float headYaw = 0f, float step = 0f, float crouch = 0f, float bodyYaw = 0f)
        {
            p.SpinePitch = spinePitch; p.HeadPitch = headPitch; p.HeadYaw = headYaw; p.Step = step; p.Crouch = crouch; p.BodyYaw = bodyYaw;
            return p;
        }

        static Dictionary<string, Pose> BuildPoses()
        {
            var d = new Dictionary<string, Pose>
            {
                // Idle: the arms hang a touch away from the body, elbows soft, hands half open.
                ["stand"] = new Pose { ArmRollL = -4f, ArmRollR = 4f, ElbowL = -6f, ElbowR = -6f },
                // Both palms lifted overhead, wrists turned in: the gather.
                ["gather_high"] = new Pose { ArmL = -152f, ArmR = -152f, ElbowL = -18f, ElbowR = -18f, ArmRollL = -10f, ArmRollR = 10f, WristPitchL = -18f, WristPitchR = -18f, SpinePitch = -6f, HeadPitch = -10f },
                // Both palms pushed out in front at chest height: a spell let go.
                ["push_forward"] = new Pose { ArmL = -74f, ArmR = -74f, ElbowL = -6f, ElbowR = -6f, WristPitchL = 16f, WristPitchR = 16f, SpinePitch = 9f, Step = 0.07f },
                // Palms together, hands cupped: a mend or a ward held to the chest.
                ["palms_cup"] = new Pose { ArmL = -52f, ArmR = -52f, ArmYawL = -18f, ArmYawR = 18f, ElbowL = -78f, ElbowR = -78f, FistL = 0.25f, FistR = 0.25f, HeadPitch = 8f },
                // A high right-hand guard, left hand loose: the combat stance a wind-up starts from.
                ["guard"] = new Pose { ArmL = -22f, ArmR = -34f, ElbowL = -58f, ElbowR = -72f, ArmRollR = 10f, SpineYaw = -8f, HeadYaw = -6f, FistR = 0.6f },
                // Sword overhead, turned into the shoulder: wind-up.
                ["windup_high"] = new Pose { ArmR = -148f, ElbowR = -26f, ArmL = -34f, ElbowL = -52f, ArmRollR = 12f, SpineYaw = -24f, SpinePitch = -7f, HeadPitch = -6f, Step = -0.05f, KneeL = 6f, KneeR = 10f, FistR = 0.85f },
                // Arm driven down and through, body over the front foot: the cut lands.
                ["strike_low"] = new Pose { ArmR = 30f, ElbowR = -6f, ArmL = -44f, ElbowL = -34f, ArmRollR = 4f, SpineYaw = 16f, SpinePitch = 15f, HeadPitch = 6f, Step = 0.13f, Crouch = 0.035f, FistR = 0.85f },
                // Right arm out level to its side: the start of a sweep.
                ["arm_out_right"] = new Pose { ArmR = -16f, ArmRollR = 96f, ElbowR = -18f, ArmL = -40f, ElbowL = -56f, SpineYaw = -26f, Step = -0.04f, FistR = 0.8f },
                // The same arm swept across the body: the sweep lands.
                ["arm_across"] = new Pose { ArmR = -12f, ArmRollR = -34f, ElbowR = -12f, ArmL = -26f, ElbowL = -60f, SpineYaw = 20f, SpinePitch = 8f, Step = 0.11f, FistR = 0.8f },
                // Spear pull-back: both hands at the waist, body coiled away.
                ["coil"] = new Pose { ArmR = -44f, ElbowR = -92f, ArmL = -58f, ElbowL = -84f, SpineYaw = -16f, SpinePitch = -3f, Step = -0.08f, Crouch = 0.02f, FistL = 0.85f, FistR = 0.85f },
                // Spear pushed out: both arms straight, body over the front foot.
                ["thrust"] = new Pose { ArmR = -96f, ElbowR = -4f, ArmL = -92f, ElbowL = -10f, SpineYaw = 4f, SpinePitch = 9f, Step = 0.18f, Crouch = 0.025f, FistL = 0.85f, FistR = 0.85f },
                // Rifle at the shoulder, left hand under the barrel.
                ["aim"] = new Pose { ArmR = -88f, ElbowR = -6f, ArmL = -78f, ElbowL = -46f, ArmYawR = -8f, ArmYawL = 12f, SpineYaw = -10f, HeadYaw = -10f, FistR = 0.8f, FistL = 0.5f },
                // Recoil: the rifle kicks back, the head follows the sight line.
                ["recoil"] = new Pose { ArmR = -78f, ElbowR = -14f, ArmL = -72f, ElbowL = -52f, SpinePitch = -5f, SpineYaw = -10f, HeadYaw = -8f, Step = -0.03f, FistR = 0.8f, FistL = 0.5f },
                // Both palms crossed in front: a shield raised.
                ["shield_up"] = new Pose { ArmL = -68f, ArmR = -72f, ElbowL = -96f, ElbowR = -96f, ArmYawL = -22f, ArmYawR = 22f, SpinePitch = 6f, Crouch = 0.03f, FistL = 0.4f, FistR = 0.4f },
                // Both arms flung out and up: a buff, a shout, a celebration.
                ["arms_wide"] = new Pose { ArmL = -38f, ArmR = -38f, ArmRollL = -118f, ArmRollR = 118f, ElbowL = -12f, ElbowR = -12f, SpinePitch = -8f, HeadPitch = -10f },
                // A bow: hand over the heart, chest folded.
                ["bow"] = new Pose { ArmR = -56f, ElbowR = -118f, ArmRollR = -34f, ArmL = 6f, ElbowL = -10f, SpinePitch = 28f, HeadPitch = 16f, FistR = 0.5f },
                // The head turned all the way to its left, shoulders following a little.
                ["look_left_90"] = new Pose { HeadYaw = 90f, SpineYaw = 12f },
                // The same to its right.
                ["look_right_90"] = new Pose { HeadYaw = -90f, SpineYaw = -12f },
                ["look_up"] = new Pose { HeadPitch = -26f },
                ["look_down"] = new Pose { HeadPitch = 32f },
                // A fist, both hands: used by any clip that only wants the hands closed.
                ["fists"] = new Pose { FistL = 1f, FistR = 1f },
                // Both hands held up in front, closed: the fist shown where the camera can see the fingers.
                ["fists_up"] = new Pose { ArmL = -64f, ArmR = -64f, ElbowL = -86f, ElbowR = -86f, ArmYawL = -10f, ArmYawR = 10f, WristPitchL = 10f, WristPitchR = 10f, FistL = 1f, FistR = 1f },
            };
            return d;
        }

        static PoseKey K(float t, string poseName) { return new PoseKey { T = t, P = Poses[poseName] }; }
        static PoseKey K(float t, Pose p) { return new PoseKey { T = t, P = p }; }
        static PoseClip Clip(string name, float duration, bool loop, params PoseKey[] keys)
        {
            return new PoseClip { Name = name, Duration = duration, Loop = loop, Keys = keys };
        }

        static Dictionary<string, PoseClip> BuildClips()
        {
            var d = new Dictionary<string, PoseClip>
            {
                // Magic cast: gather overhead, let it go, settle. The whole body is here, not only the arms.
                ["cast"] = Clip("cast", 0.9f, false,
                    K(0f, "stand"), K(0.3f, "gather_high"), K(0.5f, "gather_high"), K(0.62f, "push_forward"), K(0.82f, "stand"), K(1f, "stand")),
                // Mend: hands cupped, a small push as the healing leaves them.
                ["cast_mend"] = Clip("cast_mend", 0.85f, false,
                    K(0f, "stand"), K(0.32f, "palms_cup"), K(0.55f, "palms_cup"), K(0.68f, "push_forward"), K(0.85f, "stand"), K(1f, "stand")),
                // Ward: arms crossed, knees loaded, then open.
                ["ward"] = Clip("ward", 0.8f, false,
                    K(0f, "stand"), K(0.3f, "shield_up"), K(0.6f, "shield_up"), K(0.85f, "stand"), K(1f, "stand")),
                // Light cut: raise, strike down, recover.
                ["attack_light"] = Clip("attack_light", 0.55f, false,
                    K(0f, "stand"), K(0.3f, "windup_high"), K(0.55f, "strike_low"), K(0.8f, "guard"), K(1f, "stand")),
                // Heavy sweep: level the arm, turn the shoulders through, land across the body.
                ["attack_heavy"] = Clip("attack_heavy", 0.75f, false,
                    K(0f, "stand"), K(0.3f, "arm_out_right"), K(0.58f, "arm_across"), K(0.8f, "guard"), K(1f, "stand")),
                // Stab: the knife pulls back to the guard and drives straight out, body stepping behind the point.
                ["attack_stab"] = Clip("attack_stab", 0.5f, false,
                    K(0f, "stand"), K(0.22f, "coil"), K(0.42f, "thrust"), K(0.68f, "guard"), K(1f, "stand")),
                // Thrust: coil at the waist, drive out, recover.
                ["attack_thrust"] = Clip("attack_thrust", 0.6f, false,
                    K(0f, "stand"), K(0.26f, "coil"), K(0.5f, "thrust"), K(0.78f, "guard"), K(1f, "stand")),
                // Shot: aim, recoil, aim again, lower.
                ["attack_shoot"] = Clip("attack_shoot", 0.6f, false,
                    K(0f, "stand"), K(0.22f, "aim"), K(0.34f, "recoil"), K(0.52f, "aim"), K(1f, "stand")),
                // Gestures: the three the player can trigger (Z, B, G).
                ["gesture_bow"] = Clip("gesture_bow", 1.8f, false,
                    K(0f, "stand"), K(0.3f, "bow"), K(0.7f, "bow"), K(1f, "stand")),
                ["gesture_wave"] = Clip("gesture_wave", 2.0f, true,
                    K(0f, Pose.Lerp(Poses["stand"], Poses["arms_wide"], 0.35f)),
                    K(0.25f, new Pose { ArmR = -30f, ArmRollR = 138f, ElbowR = -22f, ArmL = -6f, ElbowL = -12f, HeadYaw = -8f }),
                    K(0.45f, new Pose { ArmR = -30f, ArmRollR = 158f, ElbowR = -2f, ArmL = -6f, ElbowL = -12f, HeadYaw = -8f }),
                    K(0.65f, new Pose { ArmR = -30f, ArmRollR = 138f, ElbowR = -22f, ArmL = -6f, ElbowL = -12f, HeadYaw = -8f }),
                    K(0.85f, new Pose { ArmR = -30f, ArmRollR = 158f, ElbowR = -2f, ArmL = -6f, ElbowL = -12f, HeadYaw = -8f }),
                    K(1f, Pose.Lerp(Poses["stand"], Poses["arms_wide"], 0.35f))),
                ["gesture_cheer"] = Clip("gesture_cheer", 1.6f, true,
                    K(0f, "stand"), K(0.25f, "arms_wide"), K(0.5f, "gather_high"), K(0.75f, "arms_wide"), K(1f, "stand")),
                // Head turns, stored separately so each direction is one drawing.
                ["look_left"] = Clip("look_left", 1.3f, false,
                    K(0f, "stand"), K(0.3f, "look_left_90"), K(0.7f, "look_left_90"), K(1f, "stand")),
                ["look_right"] = Clip("look_right", 1.3f, false,
                    K(0f, "stand"), K(0.3f, "look_right_90"), K(0.7f, "look_right_90"), K(1f, "stand")),
                ["look_up"] = Clip("look_up", 1f, false, K(0f, "stand"), K(0.4f, "look_up"), K(1f, "stand")),
                ["look_down"] = Clip("look_down", 1f, false, K(0f, "stand"), K(0.4f, "look_down"), K(1f, "stand")),
                // A fist shown closed then opened, both hands, so the transition can be seen on its own.
                ["fist_check"] = Clip("fist_check", 2f, true,
                    K(0f, "stand"), K(0.25f, "fists_up"), K(0.6f, "fists_up"), K(0.85f, "stand"), K(1f, "stand")),
            };
            return d;
        }

        public static PoseClip Get(string name)
        {
            return name != null && Clips.TryGetValue(name, out var c) ? c : null;
        }

        public static IEnumerable<string> Names { get { return Clips.Keys; } }

        /// The drawing a skill plays. Base jobs share one sheet per family; specialist classes keep their own.
        public static PoseClip ForSkill(int id)
        {
            if (id <= 0) return Get("cast");
            if (id >= 1000)
                switch (id / 1000)
                {
                    case 1: return Get("attack_shoot");   // Lattice Gunner
                    case 2: return Get("cast_mend");      // Forgewright
                    case 3: return Get("ward");           // Aegis Warden
                    case 4: return Get("attack_heavy");   // Emberblade
                    case 5: return Get("attack_thrust");  // Windrider
                    default: return Get("cast");          // Pyre-caller
                }
            switch (id / 100)
            {
                case 1: return Get("attack_heavy");   // Blade
                case 2: return Get("attack_shoot");   // Bolt
                default: return Get("cast");          // Weave
            }
        }

        /// Sample a clip at 0..1. Keys are eased with smoothstep, so every stored transition has a soft in and out.
        public static Pose Sample(PoseClip clip, float t)
        {
            if (clip == null || clip.Keys == null || clip.Keys.Length == 0) return new Pose();
            var keys = clip.Keys;
            t = Mathf.Clamp01(t);
            if (t <= keys[0].T) return keys[0].P;
            for (int i = 1; i < keys.Length; i++)
            {
                if (t > keys[i].T) continue;
                float span = keys[i].T - keys[i - 1].T;
                float u = span < 1e-4f ? 1f : Mathf.SmoothStep(0f, 1f, (t - keys[i - 1].T) / span);
                return Pose.Lerp(keys[i - 1].P, keys[i].P, u);
            }
            return keys[keys.Length - 1].P;
        }
    }
}
