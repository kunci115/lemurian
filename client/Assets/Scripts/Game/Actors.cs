using UnityEngine;

namespace Lemurian
{
    /// Procedural bodies for players, NPCs and mobs, plus a tiny animator (walk swing, bob, lunge).
    /// Marker for objects that disappear in the relaxed stance (weapons, shields).
    /// Marks a worn object that is drawn in combat. A rig-mounted weapon keeps this marker (its rig moves to
    /// the stow pose rather than disappearing) and says so with `Rig`.
    public sealed class StanceItem : MonoBehaviour { public bool Rig; }
    /// Marks the stowed copy of a hand weapon: shown only while the weapon is put away.
    public sealed class SheathItem : MonoBehaviour { }

    /// Where a prop or an effect rides on a body: the named bones and weapon anchors, so callers never hunt
    /// for a transform by name or hard-code a bone path.
    public enum AttachSocket { None, RightHand, LeftHand, RightForearm, LeftForearm, Head, Chest, Back, Hip, WeaponTip, WeaponMuzzle }

    public sealed class ActorAnim : MonoBehaviour
    {
        public bool Moving;
        public float Speed;          // ground speed in m/s from the entity updater; sets the step rate and jog/sprint blend
        public float Bob;            // floating amplitude for wisps and fish
        public float SwingDeg = 28f; // limb swing for walkers
        public Transform LegL, LegR, ArmL, ArmR, KneeL, KneeR;
        public Transform Hips, Spine, Chest, Head, FootL, FootR;   // VRM rigs: pelvis turn, trunk lean and counter-twist, level head, levelled feet
        public Transform WristL, WristR;                            // procedural bodies: the hand turns on its own pivot
        public Vector3[] FingerAxis;                                // per finger joint; zero falls back to the VRM curl axis
        float _st;                   // fighting-stance weight (two-handed weapon drawn, standing still)
        public Transform Visual;     // child that receives bob / lunge offsets
        public Quaternion HeadBase = Quaternion.identity;   // the head posture the gait asks for; Gaze looks out from it
        public bool WorldSwing;      // VRM rigs: pose bones in the character's frame on top of the rest pose
        readonly System.Collections.Generic.Dictionary<Transform, Quaternion> _rest = new System.Collections.Generic.Dictionary<Transform, Quaternion>();
        public void CaptureRest()
        {
            _rest.Clear();
            foreach (var t in new[] { LegL, LegR, ArmL, ArmR, KneeL, KneeR, Hips, Spine, Chest, Head, FootL, FootR, LLower, RLower })
                if (t != null) _rest[t] = Quaternion.Inverse(transform.rotation) * t.rotation;
        }
        /// Pitch about the character's right axis and roll about its forward axis, on top of the rest pose (VRM bones).
        void RotXZ(Transform t, float pitch, float roll)
        {
            if (t == null) return;
            if (WorldSwing && _rest.TryGetValue(t, out var r)) t.rotation = transform.rotation * Quaternion.AngleAxis(roll, Vector3.forward) * Quaternion.AngleAxis(pitch, Vector3.right) * r;
        }
        /// Bone posed in the character's frame: world = root * q * rest. Absolute, so a child does not inherit what was done to its parent.
        void W(Transform t, Quaternion q)
        {
            if (t != null && _rest.TryGetValue(t, out var r)) t.rotation = transform.rotation * q * r;
        }
        static Quaternion P(float pitch) { return Quaternion.AngleAxis(pitch, Vector3.right); }   // negative = forward
        static Quaternion Y(float yaw) { return Quaternion.AngleAxis(yaw, Vector3.up); }          // positive = left side forward

        /// Pitch, yaw and roll about the character's own axes on top of the rest pose. The pose tables are written
        /// in these three channels per joint, so one drawing can state where a limb points in space, not only bend it.
        void Rot3(Transform t, float pitch, float yaw, float roll)
        {
            if (t == null) return;
            if (WorldSwing && _rest.TryGetValue(t, out var r)) t.rotation = transform.rotation * Quaternion.Euler(pitch, yaw, roll) * r;
            else t.localRotation = Quaternion.Euler(pitch, yaw, roll);
        }
        /// Blend a VRM bone toward a pose-sheet orientation. `W` sets a bone absolutely from the character
        /// frame; this slerps from whatever the gait or an old animation just wrote, so a stored drawing can
        /// take over without a snap when the strip starts or ends.
        void BlendW(Transform t, Quaternion q, float w)
        {
            if (t == null || w <= 0.001f || !_rest.TryGetValue(t, out var r)) return;
            t.rotation = Quaternion.Slerp(t.rotation, transform.rotation * q * r, w);
        }
        /// Hands: the closed-hand weight follows the weapon and, on top of it, the pose strip's FistL/FistR.
        /// Every finger joint is a stored degree (CurlDeg) scaled by that weight, so opening and closing plays
        /// through all the stored transitions instead of snapping.
        void CurlHands(float dt)
        {
            if (Fingers == null || _fingerRest == null) return;
            float fistR = Combat && HasWeapon ? 1f : 0f;
            float fistL = Combat && HasWeapon && TwoHand ? 1f : 0f;
            if (_poseW > 0.001f && _gest <= 0f)
            {
                // A stored drawing can still close or open a hand, but the weapon's own wrap stays underneath:
                // the sheet says how hard the hand acts, the profile says how the hand holds this weapon.
                fistR = Mathf.Lerp(fistR, _poseNow.FistR, _poseW);
                fistL = Mathf.Lerp(fistL, _poseNow.FistL, _poseW);
            }
            _curl = Mathf.MoveTowards(_curl, fistR, dt * 6f);
            _curlL = Mathf.MoveTowards(_curlL, fistL, dt * 6f);
            for (int i = 0; i < Fingers.Length; i++)
            {
                if (Fingers[i] == null) continue;
                bool lf = IsLeft != null && IsLeft[i];
                float curl = lf ? _curlL : _curl;
                var grip = lf ? GripL : GripR;
                int g = FingerGroup != null && i < FingerGroup.Length ? FingerGroup[i] : 1;
                float wrap = g == 2 ? grip.Thumb : g == 0 ? grip.Index : grip.Fist;
                float deg = (CurlDeg != null ? CurlDeg[i] : 70f) * curl * wrap;
                var axis = FingerAxis != null && i < FingerAxis.Length ? FingerAxis[i] : Vector3.zero;
                // VRM finger bones are mirrored between the hands, so the old curl axis flips sign on the left;
                // a body that supplies explicit per-joint axes (the procedural hands) keeps its own sign.
                var q = axis == Vector3.zero ? CurlRot(lf ? -deg : deg) : Quaternion.AngleAxis(deg, axis);
                Fingers[i].localRotation = _fingerRest[i] * q;
            }
        }
        float _phase, _lunge, _cast, _seed, _fall, _move, _spd, _breath, _lean, _chestYaw, _sway, _armRSwing;
        int _castSchool = 1;
        // gestures (hormat, wave, cheer), idle variety and the monster flinch
        float _gest, _gestT, _gestBounce; int _gestKind; bool _restoreCombat = true;
        float _idleNext = 6f, _idleP = 1f; int _idleKind; float _flinch;
        public bool Gesturing { get { return _gest > 0f; } }
        /// 1 = hormat (a bow with the hand on the chest), 2 = wave, 3 = cheer. The weapon is put away while it plays.
        public void Gesture(int kind)
        {
            if (Dead || _gest > 0f || _lunge > 0f || _cast > 0f || kind < 1) return;
            _restoreCombat = Combat; SetCombatRaw(false);
            _gestKind = kind; _gest = 1f; _gestT = 0f;
            PlayPose(kind == 1 ? "gesture_bow" : kind == 2 ? "gesture_wave" : "gesture_cheer");
        }
        public void Flinch() { _flinch = 1f; }
        public bool Dead;
        /// Explicit mount facts: `TwoHand` means the weapon needs both hands; `RigMount` means the weapon rides
        /// the body frame in front of the chest instead of hanging from a hand socket.
        public bool TwoHand, HasWeapon, RigMount;
        /// The weapon class in hand (-1 bare) and the profile's finger wrap per hand.
        public int WeaponType = -1;
        public HandGrip GripR = new HandGrip(1f, 1f, 1f), GripL = new HandGrip(1f, 1f, 1f);
        /// Per-finger joint group (0 index, 1 other fingers, 2 thumb), so one profile can hold the index
        /// straight while the rest of the hand closes.
        public int[] FingerGroup;
        /// Aim offset: a world point the trunk and head turn toward, blended by `AimWeight`.
        public Transform AimTarget; [Range(0f, 1f)] public float AimWeight;
        static readonly string CurlAxis = System.Environment.GetEnvironmentVariable("LEMURIAN_CURLAXIS") ?? "z+";
        static Quaternion CurlRot(float deg)
        {
            float d = CurlAxis.EndsWith("-") ? -deg : deg;
            return CurlAxis[0] == 'x' ? Quaternion.Euler(d, 0, 0) : CurlAxis[0] == 'y' ? Quaternion.Euler(0, d, 0) : Quaternion.Euler(0, 0, d);
        }
        /// Stance: relaxed hides weapons and shields and uses the normal arm swing; combat draws them (two-handed weapons raise both arms).
        public bool Combat = true;
        /// Finger bones of the weapon hand: curled into a fist while a weapon is drawn.
        public Transform[] Fingers; public float[] CurlDeg; public bool[] IsLeft; Quaternion[] _fingerRest; float _curl, _curlL;
        /// Left arm chain for two-handed grips (VRM rigs only): solved with a two-bone IK toward the weapon's Grip2 anchor.
        public Transform LUpper, LLower, LHand; Quaternion _lLowerRest; Transform _grip2;
        /// Two-handed weapon rig (VRM bodies): the weapon hangs in front of the chest and both hands are solved onto its grips.
        public WeaponRig Rig; public Transform RUpper, RLower, RHand; public bool Atlantean; Quaternion _rLowerRest; float _prevT = -1f;
        /// Resolves an attach point on this body; a rig weapon answers the tip and the muzzle, everything else
        /// falls back to the nearest bone. Null means "nowhere to hang it" and the caller keeps its own anchor.
        public Transform SocketOf(AttachSocket s)
        {
            switch (s)
            {
                case AttachSocket.RightHand: return RHand != null ? RHand : WristR;
                case AttachSocket.LeftHand: return LHand != null ? LHand : WristL;
                case AttachSocket.RightForearm: return RLower != null ? RLower : WristR;
                case AttachSocket.LeftForearm: return LLower != null ? LLower : WristL;
                case AttachSocket.Head: return Head != null ? Head : Chest;
                case AttachSocket.Chest: return Chest != null ? Chest : Visual != null ? Visual : transform;
                case AttachSocket.Back: return Chest != null ? Chest : transform;
                case AttachSocket.Hip: return Hips != null ? Hips : transform;
                case AttachSocket.WeaponTip: return Rig != null && Rig.Tip != null ? Rig.Tip : RHand != null ? RHand : WristR;
                case AttachSocket.WeaponMuzzle: return Rig != null && Rig.Muzzle != null ? Rig.Muzzle : RHand != null ? RHand : WristR;
                default: return null;
            }
        }
        /// Parents a prop (trail, flash, arrow, spark) to a socket, keeping its authored local transform. Colliders
        /// on effect props are always stripped so a decorative body never pushes anything.
        public Transform Attach(Transform child, AttachSocket s, Vector3 localPos, Vector3 localEuler)
        {
            var p = SocketOf(s);
            if (p == null || child == null) return child;
            child.SetParent(p, false);
            child.localPosition = localPos; child.localRotation = Quaternion.Euler(localEuler); child.localScale = Vector3.one;
            foreach (var c in child.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
            foreach (var c in child.GetComponentsInChildren<Collider2D>(true)) Object.Destroy(c);
            return child;
        }
        public void CaptureFingers() { if (LLower != null) _lLowerRest = LLower.localRotation; if (RLower != null) _rLowerRest = RLower.localRotation; if (Fingers == null) return; _fingerRest = new Quaternion[Fingers.Length]; for (int i = 0; i < Fingers.Length; i++) _fingerRest[i] = Fingers[i] != null ? Fingers[i].localRotation : Quaternion.identity; }
        public void SetCombat(bool on)
        {
            if (_gest > 0f) { _restoreCombat = on; return; }
            SetCombatRaw(on);
        }
        float _drawAt = -1f; bool _combatInit;
        void SetCombatRaw(bool on)
        {
            if (Combat == on) return;
            Combat = on;
            // Put away at once, but draw a beat late: the hand weapon appears while the draw gesture is still
            // playing, not before it starts. A body with no draw strip simply sees a short pause.
            if (on) { _drawAt = Time.time + 0.22f; }
            else ApplyCombat(false);
        }
        void ApplyCombat(bool drawn)
        {
            foreach (var m in GetComponentsInChildren<StanceItem>(true)) if (!m.Rig) m.gameObject.SetActive(drawn);
            foreach (var m in GetComponentsInChildren<SheathItem>(true)) m.gameObject.SetActive(!drawn);
            // A rig-mounted weapon is not hidden: it moves from the chest carry to the back.
            if (Rig != null && Rig.Root != null) { Rig.Root.localPosition = drawn ? Rig.BasePos : Rig.SheathPos; Rig.Root.localRotation = Quaternion.Euler(drawn ? Rig.BaseEuler : Rig.SheathEuler); }
        }

        void Awake() { _seed = Random.value * 6.28f; }

        public void Lunge()
        {
            _lunge = 1f;
            // A weapon swing is a pose sheet too. The clip names the attack; the old numeric lunge stays as the
            // fallback for bodies with no joints of their own.
            if (_poseClip == null || !_poseClip.Name.StartsWith("attack_"))
                PlayPose(TwoHand ? "attack_thrust" : "attack_light", 0.5f);
        }
        /// The plain attack of the weapon in hand: same swing machinery as Lunge, but the strip matches the
        /// weapon — a knife stabs, sword and mace cut, bow and gun shoot, spear and staff thrust.
        public void BasicAttack(int wt, float duration = 0f)
        {
            if (Dead || _gest > 0f || _cast > 0f) return;
            _lunge = 1f;
            // The weapon class owns its swing drawing; `duration` lets the client stretch the strip to the
            // server's cooldown so a heavy mace and a quick knife do not play at the same speed.
            string clip = wt >= 0 ? WeaponKit.Profile(wt).AttackClip : TwoHand ? "attack_thrust" : "attack_light";
            PlayPose(clip, duration > 0f ? duration : 0.5f);
        }

        /// A cast: gather overhead, let the spell go, settle. Slower than a weapon swing and it never steps in.
        /// `skillId` picks the pose sheet; the school (id / 100) still colours the release mark.
        public void Cast(int skillId)
        {
            if (Dead || _gest > 0f) return;
            _castSchool = skillId >= 1000 ? skillId / 1000 : skillId / 100;
            if (_cast <= 0f) _cast = 1f;
            PlaySkillPose(skillId);
        }
        public void Die() { Dead = true; }

        // ---- pose sheets: stored joint degrees, played as a strip of drawings ----------------------------
        PoseClip _poseClip, _poseLast; float _poseT, _poseDur, _poseW; Pose _poseNow;
        float _devPoseT; bool _devFreeze;
        /// The clip on the screen now (or the one still fading out).
        public string PoseName { get { return _poseClip != null ? _poseClip.Name : _poseLast != null ? _poseLast.Name : ""; } }
        /// Play a stored drawing strip over the gait. `duration` overrides the clip's own length.
        public void PlayPose(string name, float duration = 0f)
        {
            var c = PoseKit.Get(name);
            if (c != null) StartPose(c, duration);
        }
        public void PlaySkillPose(int skillId) { StartPose(PoseKit.ForSkill(skillId), 0f); }
        public void StopPose() { _poseClip = null; }
        void StartPose(PoseClip c, float duration)
        {
            if (c == null) return;
            _poseClip = c; _poseLast = c; _poseT = 0f;
            _poseDur = duration > 0f ? duration : c.Duration;
        }
        /// Advance the strip and ease the pose weight. Every key-to-key transition is smoothstepped inside
        /// PoseKit.Sample, so a stored drawing pair always plays as a soft move rather than a snap.
        void TickPose(float dt)
        {
            if (_poseClip != null)
            {
                _poseT += dt / Mathf.Max(0.05f, _poseDur);
                if (_poseT >= 1f)
                {
                    if (_poseClip.Loop) _poseT = Mathf.Repeat(_poseT, 1f);
                    else { _poseT = 1f; _poseClip = null; }
                }
                _poseNow = PoseKit.Sample(_poseLast, Mathf.Clamp01(_poseT));
            }
            _poseW = Mathf.MoveTowards(_poseW, _poseClip != null ? 1f : 0f, dt * 9f);
        }

        static readonly string DevPose = System.Environment.GetEnvironmentVariable("LEMURIAN_POSE");   // walk | run | windup | strike | dead: freeze a pose for screenshots

        /// The target distance a two-bone chain can actually reach: never inside the joint and never past
        /// near-full extension (the solver would flip the elbow through the arm at the singularity).
        public static float ReachClamp(float d, float upper, float lower) { return Mathf.Clamp(d, 0.05f, (upper + lower) * 0.995f); }

        static void Solve(Transform upper, Transform lower, Transform hand, Vector3 target, Vector3 pole)
        {
            Vector3 S = upper.position, E = lower.position, W = hand.position;
            float a = (E - S).magnitude, b = (W - E).magnitude;
            var toT = target - S; float d = ReachClamp(toT.magnitude, a, b);
            var dir = toT.normalized;
            pole = (pole - Vector3.Dot(pole, dir) * dir).normalized;
            float ang = Mathf.Acos(Mathf.Clamp((a * a + d * d - b * b) / (2f * a * d), -1f, 1f));
            var newE = S + (dir * Mathf.Cos(ang) + pole * Mathf.Sin(ang)) * a;
            upper.rotation = Quaternion.FromToRotation(E - S, newE - S) * upper.rotation;
            Vector3 E2 = lower.position, W2 = hand.position;
            lower.rotation = Quaternion.FromToRotation(W2 - E2, (S + dir * d) - E2) * lower.rotation;
        }

        /// The weapon rig rides on the chest: it leans, twists and sways with the trunk so a drawn weapon moves with the body instead of floating in front of it.
        void RigLate()
        {
            if (!(WorldSwing && Combat && HasWeapon && Rig.Root != null && RUpper != null && RLower != null && RHand != null && LUpper != null && LLower != null && LHand != null)) return;
            float t = _cast > 0f ? -1f : _lunge > 0f ? 1f - _lunge : -1f;
            Rig.Root.localPosition = Rig.BasePos;
            Rig.Root.localRotation = Quaternion.Euler(Rig.BaseEuler);
            Rig.GripR.localPosition = Rig.GripRBase;
            float ct = _cast > 0f ? 1f - _cast : -1f;
            if (ct >= 0f) WeaponFx.Cast(this, Rig, ct, _prevT, _castSchool);
            else if (t >= 0f) WeaponFx.Pose(this, Rig, t, _prevT);
            else WeaponFx.Idle(Rig);
            _prevT = ct >= 0f ? ct : t;
            if (Rig.WType == 1)
            {
                // the carried sword hangs from the shoulder and swings with the arm on the move
                var sh = new Vector3(0.15f, 1.40f, 0f); var sq = P(_armRSwing * 0.9f);
                Rig.Root.localPosition = sh + sq * (Rig.Root.localPosition - sh);
                Rig.Root.localRotation = sq * Rig.Root.localRotation;
            }
            var pivot = new Vector3(0f, 1.22f, 0f);
            var tq = Quaternion.Euler(_lean, _chestYaw, 0f);
            var carry = new Vector3(_sway, 0.006f * _breath + 0.01f * Mathf.Sin(_phase * 2f) * _move, 0.015f * Mathf.Sin(_phase * 2f + 1f) * _move);
            Rig.Root.localPosition = pivot + tq * (Rig.Root.localPosition - pivot) + carry;
            Rig.Root.localRotation = tq * Rig.Root.localRotation;
            // A stored pose sheet also carries the weapon: its right-arm degrees swing the whole rig about the chest,
            // then the two grips solve onto the moved weapon, so hands, weapon and torso tell one drawing.
            // During a basic swing WeaponFx.Pose already flies the weapon, so the sheet must not turn it a second time.
            if (_poseW > 0.001f && _gest <= 0f && _lunge <= 0f)
            {
                var pp = _poseNow;
                float pw2 = _poseW;
                float arm = Mathf.Clamp(pp.ArmR, -155f, 45f) * pw2;
                float roll = Mathf.Clamp(pp.ArmRollR, -120f, 120f) * 0.7f * pw2;
                float yaw = Mathf.Clamp(pp.ArmYawR, -45f, 45f) * 0.6f * pw2;
                var poseQ = Quaternion.Euler(arm, yaw, roll);
                Rig.Root.localPosition = pivot + poseQ * (Rig.Root.localPosition - pivot);
                Rig.Root.localRotation = poseQ * Rig.Root.localRotation;
            }
            // Aim: a bow or a gun turns the whole mount toward the aim point and the grip solve follows, so the
            // hands never have to hold an angle the trunk does not agree with.
            if (AimTarget != null && AimWeight > 0.001f && (Rig.WType == 2 || Rig.WType == 3))
            {
                var aim = transform.InverseTransformPoint(AimTarget.position) - new Vector3(0f, 1.3f, 0f);
                float yaw = Mathf.Clamp(Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg, -60f, 60f) * AimWeight;
                Rig.Root.localRotation = Quaternion.AngleAxis(yaw, Vector3.up) * Rig.Root.localRotation;
            }
            var shaft = (Rig.Weapon != null ? Rig.Weapon : Rig.Root).up;
            bool gripR = Rig.WType != 3 && Rig.WType != 2, gripL = Rig.GripL != null && Rig.ShieldRoot == null && Rig.WType != 3;
            // Shaft weapons (mace, staff, spear) take the mixed carry: the upper hand over the shaft, the lower hand under it, fingers forward so the
            // wrists run straight on from the forearms. Sword and knife keep the hilt grip (palms toward the body, thumbs toward the blade).
            int mode = WeaponKit.GripMode(Rig.WType);   // 0 hilt at the chest, 1 mixed shaft carry, 2 hanging carry
            bool rightUpper = Rig.GripL == null || Rig.GripR.position.y >= Rig.GripL.position.y;
            // elbows carried up and out (owner: "siku dinaikkan"), not hanging under the shoulders; the hanging carry keeps its elbow back
            // shaft carry: the lower hand's elbow comes up and out, the upper hand's elbow drops to the same height (owner: both elbows level)
            Vector3 ShaftPole(bool upper, float side) { return upper ? -transform.forward * 0.5f + Vector3.down * 0.35f + transform.right * side * 0.7f : -transform.forward * 0.5f + Vector3.up * 0.2f + transform.right * side * 0.75f; }
            var poleR = mode == 1 ? ShaftPole(rightUpper, 1f) : mode == 2 ? transform.right * 0.5f - transform.forward * 0.7f + Vector3.down * 0.1f : transform.right * 0.8f + Vector3.up * 0.15f - transform.forward * 0.35f;
            var poleL = mode == 1 ? ShaftPole(!rightUpper, -1f) : -transform.right * 0.8f + Vector3.up * 0.15f - transform.forward * 0.35f;
            SolveGrip(RUpper, RLower, RHand, Rig.GripR.position, poleR, shaft, false, gripR, mode, rightUpper);
            if (Rig.ShieldRoot != null)
            {
                // the shield hangs in front of the chest and moves with the trunk; on a jab it pushes forward a little
                float push = t >= 0f ? Mathf.Sin(Mathf.Clamp01(t / 0.6f) * Mathf.PI) * 0.06f : 0f;
                var sp = new Vector3(-0.21f, 1.16f, 0.30f + push);
                Rig.ShieldRoot.localPosition = pivot + tq * (sp - pivot) + carry;
                Rig.ShieldRoot.localRotation = tq * Quaternion.Euler(0f, 100f, 0f);
            }
            if (Rig.GripL != null) SolveGrip(LUpper, LLower, LHand, Rig.GripL.position, poleL, shaft, true, gripL, mode, !rightUpper);
        }

        /// Arm onto a grip. With `close`, the hand is turned around the shaft (thumb toward the weapon's head, palm toward the body) and the wrist is
        /// placed so the shaft runs through the middle of the palm instead of through the wrist bone (the IK target is the hand bone's origin).
        void SolveGrip(Transform upper, Transform lower, Transform hand, Vector3 grip, Vector3 pole, Vector3 shaft, bool left, bool close, int mode, bool upperHand)
        {
            Solve(upper, lower, hand, grip, pole);
            if (!close || !(left ? _lHandCal : _rHandCal)) return;
            Vector3 f, n;
            if (mode == 2)
            {
                // hanging carry: palm toward the thigh, thumb down the hilt toward the blade
                n = (left ? transform.right : -transform.right); n -= Vector3.Dot(n, shaft) * shaft;
                if (n.sqrMagnitude < 1e-4f) return;
                n.Normalize();
                f = (left ? Vector3.Cross(n, shaft) : Vector3.Cross(shaft, n)).normalized;
                Solve(upper, lower, hand, grip - f * 0.055f - n * 0.02f, pole);
            }
            else if (mode == 1)
            {
                // fingers straight ahead across the shaft; the hand at the LOWER end grips from above (palm down), the hand at the upper end from
                // below (palm up): shaft up-left = right hand over, left hand under; shaft up-right = the other way round (owner's rule)
                f = transform.forward - Vector3.Dot(transform.forward, shaft) * shaft;
                if (f.sqrMagnitude < 1e-4f) return;
                f.Normalize();
                n = Vector3.Cross(f, shaft).normalized;
                if (Mathf.Abs(n.y) > 0.1f) { if (upperHand != (n.y > 0f)) n = -n; }
                else if ((n.x < 0f) == left) n = -n;              // shaft upright: palm toward the body centre
                Solve(upper, lower, hand, grip - f * 0.055f - n * 0.02f, pole);
            }
            else
            {
                if (!HandFrame(hand, lower, shaft, left, out f, out n)) return;
                Solve(upper, lower, hand, grip - f * 0.055f - n * 0.02f, pole);
                if (!HandFrame(hand, lower, shaft, left, out f, out n)) return;
            }
            hand.rotation = Quaternion.LookRotation(f, n) * Quaternion.Inverse(left ? _lHandLocal : _rHandLocal);
        }

        /// Hilt grip frame in world space: fingers across the shaft, palm facing away from the elbow side, thumb toward the blade.
        static bool HandFrame(Transform hand, Transform lower, Vector3 shaft, bool left, out Vector3 fingers, out Vector3 palm)
        {
            var back = lower.position - hand.position;
            back -= Vector3.Dot(back, shaft) * shaft;
            fingers = Vector3.zero; palm = Vector3.zero;
            if (back.sqrMagnitude < 1e-5f) return false;
            palm = -back.normalized;
            fingers = (left ? Vector3.Cross(palm, shaft) : Vector3.Cross(shaft, palm)).normalized;
            return true;
        }

        // Hand frames measured on the model at build time: fingers toward the middle knuckle, thumb toward the thumb bone, palm = their cross product.
        Quaternion _rHandLocal, _lHandLocal; bool _rHandCal, _lHandCal;
        public void CalibrateHands(Transform rMid, Transform rIndex, Transform rLittle, Transform lMid, Transform lIndex, Transform lLittle)
        {
            // palm normal from the knuckle line (index -> little) and the finger direction; the thumb bone leans into the palm and would tilt it
            if (RHand != null && rMid != null && rIndex != null && rLittle != null)
            {
                var f = RHand.InverseTransformDirection(rMid.position - RHand.position).normalized;
                var across = RHand.InverseTransformDirection(rLittle.position - rIndex.position).normalized;
                var n = Vector3.Cross(across, f);
                if (System.Environment.GetEnvironmentVariable("LEMURIAN_BONEDBG") != null) Debug.Log("HANDCAL R f=" + f.ToString("F2") + " across=" + across.ToString("F2") + " n=" + n.ToString("F2"));
                if (n.sqrMagnitude > 1e-6f) { _rHandLocal = Quaternion.LookRotation(f, n.normalized); _rHandCal = true; }
            }
            if (LHand != null && lMid != null && lIndex != null && lLittle != null)
            {
                var f = LHand.InverseTransformDirection(lMid.position - LHand.position).normalized;
                var across = LHand.InverseTransformDirection(lLittle.position - lIndex.position).normalized;
                var n = Vector3.Cross(f, across);
                if (System.Environment.GetEnvironmentVariable("LEMURIAN_BONEDBG") != null) Debug.Log("HANDCAL L f=" + f.ToString("F2") + " across=" + across.ToString("F2") + " n=" + n.ToString("F2"));
                if (n.sqrMagnitude > 1e-6f) { _lHandLocal = Quaternion.LookRotation(f, n.normalized); _lHandCal = true; }
            }
        }

        void LateUpdate()
        {
            if (Rig != null) { RigLate(); return; }
            if (!(Combat && TwoHand && HasWeapon)) return;
            if (_grip2 == null) foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == "Grip2") { _grip2 = t; break; }
            if (_grip2 == null) return;
            // The off hand closes on the weapon's second grip: the left arm on every class but the bow, whose
            // right hand draws the string. A VRM body solves its own bones; a procedural body solves the
            // forearm pivot and puts the wrist on the grip.
            bool leftHolds = WeaponType >= 0 && WeaponKit.Profile(WeaponType).PrimaryL;
            var pole = (leftHolds ? transform.right : -transform.right) * 0.7f + Vector3.down * 0.7f - transform.forward * 0.2f;
            if (leftHolds)
            {
                if (ArmR != null && RLower != null && WristR != null) Solve(ArmR, RLower, WristR, _grip2.position, pole);
            }
            else if (LUpper != null && LLower != null && LHand != null) Solve(LUpper, LLower, LHand, _grip2.position, pole);
            else if (ArmL != null && LLower != null && WristL != null) Solve(ArmL, LLower, WristL, _grip2.position, pole);
        }

        /// Knee flexion over one stride (phase 0 = thigh passing under the body on the swing, pi/2 = heel strike, pi = mid stance).
        static float Knee(float ph, float run)
        {
            float swing = Mathf.Pow(Mathf.Clamp01(Mathf.Cos(ph - 0.35f)), 1.4f) * (52f + 28f * run);  // the shin folds up as the leg swings through
            float load = Mathf.Pow(Mathf.Clamp01(Mathf.Sin(ph - 1.2f)), 2f) * (12f + 10f * run);      // and gives a little as the body lands on it
            return swing + load;
        }

        /// Body motion of an attack with a mounted weapon: the shoulders wind up and come through, the trunk leans into the blow,
        /// the knees take the weight and the body steps in. Everything is keyed to the same 0..1 time as WeaponFx.Pose.
        static void AttackBody(int wt, float t, out float yaw, out float lean, out float crouch, out float step)
        {
            float Sm(float a, float b) { return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t)); }
            yaw = lean = crouch = step = 0f;
            switch (wt)
            {
                case 4: { float w = Sm(0f, 0.45f), c = Sm(0.45f, 0.7f), r = Sm(0.78f, 1f); yaw = Mathf.Lerp(28f * w, -22f, c) * (1f - r); lean = Mathf.Lerp(-8f * w, 20f, c) * (1f - r); crouch = 20f * c * (1f - r); step = 0.18f * c * (1f - r); break; }   // mace: high wind-up, slam
                case 1: { float w = Sm(0f, 0.35f), c = Sm(0.35f, 0.65f), r = Sm(0.7f, 1f); yaw = Mathf.Lerp(30f * w, -34f, c) * (1f - r); lean = Mathf.Lerp(-5f * w, 12f, c) * (1f - r); crouch = 12f * c * (1f - r); step = 0.14f * c * (1f - r); break; }     // sword: shoulders turn through the cut
                case 6: { float w = Sm(0f, 0.25f), c = Sm(0.25f, 0.42f), r = Sm(0.62f, 1f); yaw = Mathf.Lerp(18f * w, -26f, c) * (1f - r); lean = Mathf.Lerp(-3f * w, 16f, c) * (1f - r); crouch = 12f * c * (1f - r); step = 0.22f * c * (1f - r); break; }    // spear: long thrust
                case 0: { float w = Sm(0f, 0.22f), c = Sm(0.22f, 0.4f), r = Sm(0.62f, 1f); yaw = Mathf.Lerp(14f * w, -16f, c) * (1f - r); lean = Mathf.Lerp(-5f * w, 11f, c) * (1f - r); crouch = 8f * c * (1f - r); step = Mathf.Lerp(-0.06f * w, 0.26f, c) * (1f - r); break; }   // knife: draw back, stab in
                case 3: { float k = Mathf.Exp(-Mathf.Abs(t - 0.28f) * 14f) * (t > 0.24f ? 1f : Sm(0f, 0.24f)); yaw = 3f * k; lean = -5f * k; crouch = 4f * k; step = -0.03f * k; break; }                                                                     // gun: recoil
                case 2: { float d = Sm(0f, 0.38f) * (1f - Sm(0.42f, 0.5f)); float rel = t > 0.42f ? Mathf.Exp(-Mathf.Abs(t - 0.46f) * 16f) : 0f; yaw = 8f * d; lean = -3f * d + 3f * rel; crouch = 3f * d; break; }                                            // bow: draw, release
                default: { float w = Sm(0f, 0.3f), c = Sm(0.3f, 0.52f), r = Sm(0.7f, 1f); yaw = Mathf.Lerp(12f * w, -14f, c) * (1f - r); lean = Mathf.Lerp(-6f * w, 14f, c) * (1f - r); crouch = 10f * c * (1f - r); step = 0.14f * c * (1f - r); break; }   // staff: raise, thrust
            }
        }

        void Update()
        {
            if (Visual == null) return;
            if (!_combatInit)
            {
                // A body spawns stowed, then draws if it arrives in combat: the weapon mounts and the sheath
                // mounts start the way the stance says, and nothing appears in hand before it is drawn.
                _combatInit = true;
                ApplyCombat(false);
                if (Combat) _drawAt = Time.time + 0.22f;
            }
            if (_drawAt > 0f && Time.time >= _drawAt) { _drawAt = -1f; if (Combat) ApplyCombat(true); }
            float dt = Time.deltaTime;
            if (DevPose != null && name == "Me")
            {
                if (DevPose == "walk" || DevPose == "run") { Moving = true; _phase = float.TryParse(System.Environment.GetEnvironmentVariable("LEMURIAN_PHASE"), out var ph) ? ph : 0.8f; _move = 1f; _spd = DevPose == "run" ? 8.5f : 5.5f; dt = 0f; }
                else if (DevPose == "windup") _lunge = 0.7f;      // t = 0.3: arm raised
                else if (DevPose == "strike") _lunge = 0.45f;     // t = 0.55: arm coming down
                else if (DevPose == "stab") { _lunge = 0.6f; dt = 0f; }   // t = 0.4: plain attack at full extension
                else if (DevPose == "gather") { _cast = 0.72f; dt = 0f; }   // t = 0.28: both hands overhead
                else if (DevPose == "release") { _cast = 0.42f; dt = 0f; }  // t = 0.58: spell let go, arms forward
                else if (DevPose == "dead") Dead = true;
                else if (DevPose == "hormat" || DevPose == "wave" || DevPose == "cheer")
                {
                    if (!Gesturing) Gesture(DevPose == "hormat" ? 1 : DevPose == "wave" ? 2 : 3);
                    _gestT = 0.8f; _gest = 1f; dt = 0f;
                }
                // Any stored drawing strip can also be frozen for a screenshot: LEMURIAN_POSE=<clip name>,
                // LEMURIAN_POSET=<0..1 time in the strip>. The old shortcuts above map onto the same strips.
                string devClip = DevPose;
                float devT = float.TryParse(System.Environment.GetEnvironmentVariable("LEMURIAN_POSET"), out var pt) ? Mathf.Clamp01(pt) : 0.5f;
                if (DevPose == "windup") { devClip = "attack_light"; devT = 0.3f; }
                else if (DevPose == "strike") { devClip = "attack_light"; devT = 0.55f; }
                else if (DevPose == "gather") { devClip = "cast"; devT = 0.3f; }
                else if (DevPose == "release") { devClip = "cast"; devT = 0.62f; }
                else if (DevPose == "hormat") { devClip = "gesture_bow"; devT = 0.45f; }
                else if (DevPose == "wave") { devClip = "gesture_wave"; devT = 0.35f; }
                else if (DevPose == "cheer") { devClip = "gesture_cheer"; devT = 0.25f; }
                if (PoseKit.Get(devClip) != null) { if (PoseName != devClip) PlayPose(devClip); _devPoseT = devT; _devFreeze = true; }
            }
            TickPose(dt);
            if (_devFreeze)
            {
                // a frozen strip ignores time and holds exactly one drawing
                _poseW = 1f; _poseT = _devPoseT;
                _poseNow = PoseKit.Sample(_poseLast, _poseT);
                // keep _devFreeze set: a still must hold this drawing even after the strip would have ended
            }
            // Death: topple backwards and sink, ease back up on revive.
            _fall = Mathf.MoveTowards(_fall, Dead ? 1f : 0f, dt * (Dead ? 1.6f : 2.5f));
            if (_fall > 0f)
            {
                float f = Mathf.SmoothStep(0f, 1f, _fall);
                Visual.localRotation = Quaternion.Euler(-88f * f, 0, 0);
                Visual.localPosition = new Vector3(0, 0.18f * f, 0);
                if (Dead) return;
            }
            else Visual.localRotation = Quaternion.identity;

            // Gestures run to their end on every body, VRM or not: the pose strip does the acting, the timer returns
            // the weapons and closes the strip when the drawing sequence is done.
            float gk = 0f;
            if (_gest > 0f)
            {
                _gestT += dt;
                float gDur = _gestKind == 3 ? 2.0f : _gestKind == 2 ? 2.2f : 1.8f;
                _gest = 1f - _gestT / gDur;
                gk = Mathf.Sin(Mathf.Clamp01(_gestT / gDur) * Mathf.PI);
                if (_gest <= 0f)
                {
                    _gest = 0f;
                    SetCombatRaw(_restoreCombat);
                    if (_poseClip != null && _poseClip.Name.StartsWith("gesture_")) _poseClip = null;
                }
            }
            CurlHands(dt);

            // Gait: the step rate follows the real ground speed so the feet keep time with the ground; 5.5 m/s is a jog, 8.5 a sprint.
            _move = Mathf.MoveTowards(_move, Moving ? 1f : 0f, dt * 7f);
            float target = Moving ? Mathf.Max(Speed, 2f) : 0f;
            _spd = Mathf.Lerp(_spd, target, 1f - Mathf.Exp(-8f * dt));
            float run = Mathf.Clamp01((_spd - 5.5f) / 3f);
            float rate = _spd > 0.1f ? Mathf.PI * (1.7f + 0.3f * _spd) : 9f;
            _phase += dt * (_move > 0.001f ? rate : 0f);
            _breath = Mathf.Sin(Time.time * 1.25f + _seed);
            float swing = Mathf.Sin(_phase) * SwingDeg * _move;

            if (!WorldSwing) { Simple(swing, dt); return; }

            bool rigOn = Rig != null && Combat && HasWeapon && _gest <= 0f;
            bool twoHand = Combat && TwoHand && HasWeapon;
            // Ready stance while standing with a weapon drawn: feet shoulder-width apart, a small stagger, knees soft. Never a step forward.
            _st = Mathf.MoveTowards(_st, twoHand && !Moving ? 1f : 0f, dt * 4f);
            float ready = Combat && HasWeapon ? 1f : 0f;
            float phL = _phase, phR = _phase + Mathf.PI;
            float amp = Mathf.Lerp(30f, 42f, run) * _move;
            float hipL = -amp * Mathf.Sin(phL), hipR = -amp * Mathf.Sin(phR);                       // thigh pitch, negative = forward
            float baseKnee = (6f + 10f * run + 5f * ready) * _move;                                   // a jogger never locks the knee
            float shinL = hipL + Knee(phL, run) * _move + baseKnee, shinR = hipR + Knee(phR, run) * _move + baseKnee;
            _lean = (5f + 7f * run + 3f * ready) * _move;                                             // trunk leans into the run
            float hipYaw = 7f * Mathf.Sin(phL) * _move;                                               // pelvis turns with the swinging leg
            _chestYaw = -hipYaw * 1.25f;                                                              // shoulders counter it
            float hipRoll = 4f * Mathf.Cos(phL) * _move;                                              // pelvis dips on the swing side
            _sway = 0.012f * Mathf.Sin(phL) * _move;
            float idle = 1f - _move;

            // Attack: the whole body swings, not only the weapon.
            float aYaw = 0f, aLean = 0f, aCrouch = 0f, aStep = 0f;
            if (_lunge > 0f)
            {
                float tt = 1f - _lunge;
                if (rigOn) AttackBody(Rig.WType, tt, out aYaw, out aLean, out aCrouch, out aStep);
                else
                {
                    float w = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.4f, tt)), c = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.4f, 0.75f, tt)), r = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.8f, 1f, tt));
                    aYaw = Mathf.Lerp(16f * w, -18f, c) * (1f - r); aLean = Mathf.Lerp(-6f * w, 10f, c) * (1f - r); aCrouch = 8f * c * (1f - r);
                }
            }
            // Cast: the chest opens and the weight settles back while the spell gathers, then the whole trunk drives
            // forward as it is let go. No step in, unlike a weapon swing.
            float cLean = 0f, cCrouch = 0f, cStep = 0f;
            if (_cast > 0f)
            {
                float ct2 = 1f - _cast;
                float w = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.45f, ct2));
                float c = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.56f, ct2));
                float r2 = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.72f, 1f, ct2));
                cLean = Mathf.Lerp(-7f * w, 10f, c) * (1f - r2);
                cCrouch = Mathf.Lerp(2f * w, 7f, c) * (1f - r2);
                cStep = Mathf.Lerp(0f, 0.1f, c) * (1f - r2);
            }
            // Ready stance: trunk leans in, pelvis tilts and sits back, knees soft (owner: "badan condong ke depan, pantat agak mundur").
            _lean += 6f * _st;
            float hipPitch = 5f * _st;
            _lean += aLean + cLean; _chestYaw += aYaw; hipYaw += aYaw * 0.45f;
            hipL -= (aCrouch + cCrouch) * 0.5f; hipR -= (aCrouch + cCrouch) * 0.5f; shinL += (aCrouch + cCrouch) * 0.5f; shinR += (aCrouch + cCrouch) * 0.5f;
            float drop = 0.9f * (1f - Mathf.Cos((aCrouch + cCrouch) * 0.5f * Mathf.Deg2Rad));

            // trunk, parents first
            W(Hips, Y(hipYaw) * Quaternion.AngleAxis(hipRoll, Vector3.forward) * P(hipPitch));
            W(Spine, P(_lean * 0.5f + 1.0f * _breath * idle) * Y(_chestYaw * 0.4f));
            W(Chest, P(_lean + 1.6f * _breath * idle) * Y(_chestYaw));

            // legs: the shin is posed absolutely, thigh pitch plus knee flexion, so the knee never bends backwards
            if (_st > 0.001f)
            {
                float sHipL = -18f - aCrouch * 0.5f, sHipR = 2f - aCrouch * 0.5f, sShinL = 10f + aCrouch * 0.5f, sShinR = 16f + aCrouch * 0.5f;
                RotXZ(LegL, Mathf.Lerp(hipL, sHipL, _st), -9f * _st);
                RotXZ(LegR, Mathf.Lerp(hipR, sHipR, _st), 9f * _st);
                RotXZ(KneeL, Mathf.Lerp(shinL, sShinL, _st), 0f);
                RotXZ(KneeR, Mathf.Lerp(shinR, sShinR, _st), 0f);
                W(FootL, P(Mathf.Lerp(shinL * 0.45f, 0f, _st)));
                W(FootR, P(Mathf.Lerp(shinR * 0.45f, 0f, _st)));
            }
            else
            {
                W(LegL, P(hipL)); W(LegR, P(hipR));
                W(KneeL, P(shinL)); W(KneeR, P(shinR));
                W(FootL, P(shinL * 0.45f)); W(FootR, P(shinR * 0.45f));
            }
            W(Head, Y(_chestYaw * 0.2f));                                                             // the head stays level and looks where it goes

            // idle variety: now and then shift weight, look around or roll the shoulders, so nobody stands like a statue
            if (_move < 0.05f && _gest <= 0f && _lunge <= 0f && _cast <= 0f)
            {
                _idleNext -= dt;
                if (_idleP >= 1f && _idleNext <= 0f) { _idleKind = Random.Range(0, 3); _idleP = 0f; _idleNext = Random.Range(5f, 11f); }
            }
            else if (_move >= 0.05f) _idleP = 1f;
            float idleAmt = 0f;
            if (_idleP < 1f) { _idleP = Mathf.Min(1f, _idleP + dt / (_idleKind == 1 ? 3.2f : 2.4f)); idleAmt = Mathf.Sin(_idleP * Mathf.PI); }
            if (idleAmt > 0f)
            {
                if (_idleKind == 0) { W(Hips, Y(hipYaw) * Quaternion.AngleAxis(hipRoll + 4f * idleAmt, Vector3.forward) * P(hipPitch)); }
                else if (_idleKind == 1) { W(Head, Y(_chestYaw * 0.2f + 38f * idleAmt * Mathf.Sin(_idleP * Mathf.PI * 2f))); }
                else { W(Chest, P(_lean - 6f * idleAmt + 1.6f * _breath * idle) * Y(_chestYaw)); }
            }

            // gestures: hormat, wave, cheer (the timer above ticks them; this is the VRM body language)
            if (gk > 0f)
            {
                if (_gestKind == 1) { W(Chest, P(_lean + 30f * gk) * Y(_chestYaw)); W(Spine, P(_lean * 0.5f + 12f * gk)); W(Head, Y(0f) * P(8f * gk)); }
            }

            // arms: opposite to the legs, elbows carried bent while on the move
            var qc = Y(_chestYaw);
            float armAmp = Mathf.Lerp(22f, 34f, run) * _move;
            float armL = armAmp * Mathf.Sin(phL), armR = armAmp * Mathf.Sin(phR);                     // positive = back (same side as the forward leg)
            _armRSwing = armR;
            float elbow = (62f + 16f * run) * _move;
            float elbowL = elbow + 12f * Mathf.Clamp01(-Mathf.Sin(phL)) * _move, elbowR = elbow + 12f * Mathf.Clamp01(-Mathf.Sin(phR)) * _move;
            bool hold = TwoHand && Combat;
            bool leftFree = !(rigOn && Rig.GripL != null) && !(hold && !rigOn);
            // Standing easy is not standing stiff: shoulders a little open, elbows soft, hands a touch forward (owner: "bahu agak dibuka").
            float open = (9f - 4f * _move), easeBack = 3f * idle, easeElbow = 14f * idle;
            Quaternion qL = qc * Quaternion.AngleAxis(-open, Vector3.forward), qR = qc * Quaternion.AngleAxis(open, Vector3.forward);
            if (leftFree) { W(ArmL, qL * P(armL + easeBack - 3f * ready + aYaw * 0.3f)); W(LLower, qL * P(armL + easeBack - elbowL - easeElbow - 19f * ready + aYaw * 0.3f)); }
            else if (!rigOn) { W(ArmL, qc * P(-58f)); if (LLower != null) LLower.localRotation = _lLowerRest; }
            else { W(ArmL, qc * P(0f)); if (LLower != null) LLower.localRotation = _lLowerRest; }
            if (rigOn)
            {
                W(ArmR, qc * P(0f));
                if (RLower != null) RLower.localRotation = _rLowerRest;
            }
            else if (_lunge <= 0f)
            {
                if (hold) { W(ArmR, qc * P(-48f)); if (RLower != null) RLower.localRotation = _rLowerRest; }
                else { W(ArmR, qR * P(armR + easeBack - 3f * ready)); W(RLower, qR * P(armR + easeBack - elbowR - easeElbow - 19f * ready)); }
            }
            if (_cast > 0f && !rigOn && _lunge <= 0f)
            {
                // Both hands gather the spell overhead, then sweep forward as it lets go. Weapon rigs get the same
                // movement from WeaponFx.Cast, so the hands and the weapon never disagree.
                float ct2 = 1f - _cast;
                float up = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.45f, ct2));
                float rel = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.56f, ct2));
                float back = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.72f, 1f, ct2));
                float pitch = Mathf.Lerp(Mathf.Lerp(0f, -140f, up), -38f, rel) * (1f - back);
                W(ArmR, qc * P(pitch)); if (RLower != null) RLower.localRotation = _rLowerRest;
                W(ArmL, qc * P(pitch * 0.9f)); if (LLower != null) LLower.localRotation = _lLowerRest;
            }

            if (gk > 0f)
            {
                if (_gestKind == 1)
                {
                    // hand over the heart, the other arm at the side
                    W(ArmR, qc * P(-55f * gk) * Quaternion.AngleAxis(-35f * gk, Vector3.forward)); W(RLower, qc * P(-125f * gk));
                }
                else if (_gestKind == 2)
                {
                    float wv = Mathf.Sin(_gestT * 9f) * 22f;
                    W(ArmR, qc * Quaternion.AngleAxis(140f * gk, Vector3.forward) * P(0f)); W(RLower, qc * Quaternion.AngleAxis((38f + wv) * gk, Vector3.forward));
                }
                else
                {
                    float bounce = Mathf.Abs(Mathf.Sin(_gestT * 7f));
                    W(ArmR, qc * Quaternion.AngleAxis(155f * gk, Vector3.forward)); W(ArmL, qc * Quaternion.AngleAxis(-155f * gk, Vector3.forward));
                    W(RLower, qc * Quaternion.AngleAxis(-25f * gk * bounce, Vector3.forward)); W(LLower, qc * Quaternion.AngleAxis(25f * gk * bounce, Vector3.forward));
                    _gestBounce = bounce * 0.07f * gk;
                }
            }
            float y = Bob > 0f ? Mathf.Sin(Time.time * 2.1f + _seed) * Bob : (0.045f + 0.03f * run) * Mathf.Pow(Mathf.Sin(_phase), 2f) * _move;
            if (_cast > 0f) _cast = Mathf.Max(0f, _cast - dt * 1.15f); // ~0.87 s from gather to settled
            if (_gestKind == 3 && gk > 0f) y += _gestBounce;
            float z = aStep + cStep;
            if (_lunge > 0f)
            {
                float lungeRate = Rig != null ? (Rig.WType == 4 ? 2.0f : Rig.WType == 2 ? 2.2f : Rig.WType == 0 ? 3.2f : 2.6f) : 2.6f;
                _lunge = Mathf.Max(0f, _lunge - dt * lungeRate);
                // Unarmed: wind-up (first 40%) raises the arm and leans back; strike slams it down and lunges forward.
                float t = 1f - _lunge;
                if (!rigOn)
                {
                    float arm = t < 0.4f ? Mathf.Lerp(0f, -150f, t / 0.4f) : Mathf.Lerp(-150f, 25f, (t - 0.4f) / 0.6f);
                    z = t < 0.4f ? -0.12f * (t / 0.4f) : Mathf.Lerp(-0.12f, 0.5f, Mathf.Sin(Mathf.Clamp01((t - 0.4f) / 0.35f) * Mathf.PI * 0.5f)) * (1f - Mathf.Clamp01((t - 0.75f) / 0.25f));
                    W(ArmR, qc * P(arm)); W(RLower, qc * P(arm - 25f)); W(ArmL, qc * P(arm * 0.4f)); W(LLower, qc * P(arm * 0.4f - 20f));
                }
            }

            // pose strip over the whole VRM body: the stored degrees have the last word, blended in over whatever
            // the gait, the old cast sweep or a gesture left on the bones. On a weapon-rig body the gripping arms are
            // left to the rig's IK (the hands must stay on the shaft); legs, hips, spine, head and any free arm still
            // follow the sheet, so a skill drawing is felt over the whole body.
            float pw = _poseW;
            // A drawing is authored standing. Over a walk the legs keep the gait: blending the sheet's planted legs
            // under a moving body froze both feet side by side (owner: "kalo lg sambil jalan nembak, kadang ada kaki
            // sejajar sambil jalan"). The trunk, arms and head still take the drawing at full weight.
            float legPw = pw * Mathf.Lerp(1f, 0.10f, _move);
            bool armLPose = !rigOn || Rig.GripL == null;
            if (pw > 0.001f)
            {
                var pp = _poseNow;
                if (legPw > 0.001f)
                {
                    BlendW(LegL, P(pp.HipL) * Y(pp.HipYawL) * Quaternion.AngleAxis(pp.HipRollL, Vector3.forward), legPw);
                    BlendW(LegR, P(pp.HipR) * Y(pp.HipYawR) * Quaternion.AngleAxis(pp.HipRollR, Vector3.forward), legPw);
                    BlendW(KneeL, P(pp.HipL + pp.KneeL), legPw);
                    BlendW(KneeR, P(pp.HipR + pp.KneeR), legPw);
                    BlendW(FootL, P((pp.HipL + pp.KneeL) * 0.45f + pp.AnkleL), legPw);
                    BlendW(FootR, P((pp.HipR + pp.KneeR) * 0.45f + pp.AnkleR), legPw);
                }
                if (armLPose)
                {
                    BlendW(ArmL, Y(pp.ArmYawL) * Quaternion.AngleAxis(pp.ArmRollL, Vector3.forward) * P(pp.ArmL), pw);
                    BlendW(LLower, Y(pp.ArmYawL) * Quaternion.AngleAxis(pp.ArmRollL, Vector3.forward) * P(pp.ArmL + pp.ElbowL), pw);
                }
                if (!rigOn)
                {
                    BlendW(ArmR, Y(pp.ArmYawR) * Quaternion.AngleAxis(pp.ArmRollR, Vector3.forward) * P(pp.ArmR), pw);
                    BlendW(RLower, Y(pp.ArmYawR) * Quaternion.AngleAxis(pp.ArmRollR, Vector3.forward) * P(pp.ArmR + pp.ElbowR), pw);
                }
                BlendW(Spine, P(pp.SpinePitch * 0.45f) * Y(pp.SpineYaw * 0.4f), pw);
                BlendW(Chest, P(pp.SpinePitch) * Y(pp.SpineYaw), pw);
                BlendW(Head, P(pp.HeadPitch) * Y(pp.HeadYaw) * Quaternion.AngleAxis(pp.HeadRoll, Vector3.forward), pw);
            }
            float poseCrouch = pw > 0.001f ? _poseNow.Crouch * pw : 0f;
            float poseStep = pw > 0.001f ? _poseNow.Step * pw : 0f;
            Visual.localPosition = new Vector3(_sway, y - 0.07f * _st - drop - poseCrouch, z - 0.06f * _st + poseStep);
        }

        /// Procedural bodies (NPCs, mobs, the player's own body): hinge swing on the limb pivots, then a stored
        /// pose strip blended over it. Every channel below is one the pose tables author, so a skill states its
        /// whole body — hips, knees, shoulders, elbows, wrists, spine, head, hands — in one degree sheet.
        void Simple(float swing, float dt)
        {
            float run = Mathf.Clamp01((_spd - 5.5f) / 3f);
            float phL = _phase, phR = _phase + Mathf.PI;

            // ---- gait: the base drawing the pose strip is blended over
            float hipL = swing, hipR = -swing;
            float hipOutL = 0f, hipOutR = 0f, hipYawL = 0f, hipYawR = 0f;
            float kneeL = Knee(phL, run) * _move, kneeR = Knee(phR, run) * _move;
            float armL = -swing * 0.8f, armR = swing * 0.8f;
            float armYawL = 0f, armYawR = 0f, armOutL = 0f, armOutR = 0f;
            float bend = 12f + 22f * _move + 12f * run;                        // elbows carried bent, a little more on the run
            float elbowL = -(bend + 8f * Mathf.Clamp01(-Mathf.Sin(phL)) * _move);
            float elbowR = -(bend + 8f * Mathf.Clamp01(-Mathf.Sin(phR)) * _move);
            bool hold = TwoHand && Combat && _poseW < 0.001f;
            if (hold) { armL = -58f; armR = -48f; elbowL = -72f; elbowR = -72f; }   // both hands on the haft, elbows tucked

            float y = Bob > 0f ? Mathf.Sin(Time.time * 2.1f + _seed) * Bob : (0.03f + 0.02f * run) * (1f - Mathf.Abs(Mathf.Sin(_phase))) * _move;
            float z = 0f;
            if (_lunge > 0f)
            {
                _lunge = Mathf.Max(0f, _lunge - dt * 2.6f);
                float t = 1f - _lunge;
                float arm = t < 0.4f ? Mathf.Lerp(0f, -150f, t / 0.4f) : Mathf.Lerp(-150f, 25f, (t - 0.4f) / 0.6f);
                z = t < 0.4f ? -0.12f * (t / 0.4f) : Mathf.Lerp(-0.12f, 0.5f, Mathf.Sin(Mathf.Clamp01((t - 0.4f) / 0.35f) * Mathf.PI * 0.5f)) * (1f - Mathf.Clamp01((t - 0.75f) / 0.25f));
                if (_poseW < 0.001f) { armR = arm; armL = arm * 0.4f; }
            }

            // ---- pose strip: a stored drawing, eased in on top of the gait
            float w = _poseW;
            float sPitch = 0f, sYaw = 0f, sRoll = 0f, hPitch = 0f, hYaw = 0f, hRoll = 0f;
            float wPitchL = 0f, wPitchR = 0f, wYawL = 0f, wYawR = 0f, wRollL = 0f, wRollR = 0f;
            if (w > 0.001f)
            {
                var p = _poseNow;
                hipL = Mathf.Lerp(hipL, p.HipL, w); hipR = Mathf.Lerp(hipR, p.HipR, w);
                hipOutL = p.HipRollL * w; hipOutR = p.HipRollR * w;
                hipYawL = p.HipYawL * w; hipYawR = p.HipYawR * w;
                kneeL = Mathf.Lerp(kneeL, p.KneeL, w); kneeR = Mathf.Lerp(kneeR, p.KneeR, w);
                armL = Mathf.Lerp(armL, p.ArmL, w); armR = Mathf.Lerp(armR, p.ArmR, w);
                armYawL = p.ArmYawL * w; armYawR = p.ArmYawR * w;
                armOutL = p.ArmRollL * w; armOutR = p.ArmRollR * w;
                elbowL = Mathf.Lerp(elbowL, p.ElbowL, w); elbowR = Mathf.Lerp(elbowR, p.ElbowR, w);
                wPitchL = p.WristPitchL * w; wPitchR = p.WristPitchR * w;
                wYawL = p.WristYawL * w; wYawR = p.WristYawR * w;
                wRollL = p.WristRollL * w; wRollR = p.WristRollR * w;
                sPitch = p.SpinePitch * w; sYaw = p.SpineYaw * w; sRoll = p.SpineRoll * w;
                hPitch = p.HeadPitch * w; hYaw = p.HeadYaw * w; hRoll = p.HeadRoll * w;
                y -= p.Crouch * w;
                z = Mathf.Lerp(z, p.Step, w);
            }
            // Aim offset, layered on top of the gait and the drawing: the trunk turns a little toward the
            // point, the head turns the rest of the way. Bounded so the body never corkscrews to face backwards.
            if (AimTarget != null && AimWeight > 0.001f)
            {
                var aim = transform.InverseTransformPoint(AimTarget.position) - new Vector3(0f, 1.3f, 0f);
                float flat = Mathf.Max(0.05f, new Vector2(aim.x, aim.z).magnitude);
                float yaw = Mathf.Clamp(Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg, -25f, 25f) * AimWeight;
                float pitch = Mathf.Clamp(-Mathf.Atan2(aim.y, flat) * Mathf.Rad2Deg, -20f, 20f) * AimWeight;
                sYaw += yaw; sPitch += pitch;
                hYaw += Mathf.Clamp(yaw * 1.6f, -50f, 50f) - yaw;
                hPitch += Mathf.Clamp(pitch * 1.5f, -30f, 30f) - pitch;
            }

            Rot3(LegL, hipL, hipYawL, hipOutL); Rot3(LegR, hipR, hipYawR, hipOutR);
            Rot3(KneeL, kneeL, 0f, 0f); Rot3(KneeR, kneeR, 0f, 0f);
            Rot3(ArmL, armL, armYawL, armOutL); Rot3(ArmR, armR, armYawR, armOutR);
            Rot3(LLower, elbowL, 0f, 0f); Rot3(RLower, elbowR, 0f, 0f);
            if (WristL != null) WristL.localRotation = Quaternion.Euler(wPitchL, wYawL, wRollL);
            if (WristR != null) WristR.localRotation = Quaternion.Euler(wPitchR, wYawR, wRollR);
            if (Chest != null) Chest.localRotation = Quaternion.Euler(sPitch, sYaw, sRoll);

            if (_flinch > 0f)
            {
                _flinch = Mathf.Max(0f, _flinch - dt * 4.5f);
                float f = Mathf.Sin(_flinch * Mathf.PI);
                Visual.localRotation = Quaternion.Euler(-14f * f, 0f, 6f * f * Mathf.Sign(Mathf.Sin(_seed)));
                z -= 0.10f * f;
            }
            else if (_move < 0.05f && Bob <= 0f && _fall <= 0f)
            {
                // several idles per body: a slow sway and a head-turn offset by the seed, so a row of NPCs never moves together
                Visual.localRotation = Quaternion.Euler(0f, 4f * Mathf.Sin(Time.time * 0.45f + _seed), 0.8f * Mathf.Sin(Time.time * 0.7f + _seed * 2f));
                // and the head looks about on its own slower cycle, so a market row is never a rank of statues
                HeadBase = Quaternion.Euler(2.5f * Mathf.Sin(Time.time * 0.63f + _seed), 16f * Mathf.Sin(Time.time * 0.29f + _seed * 1.7f), 0f);
            }
            else HeadBase = Quaternion.identity;
            if (w > 0.001f && Mathf.Abs(_poseNow.BodyYaw) > 0.001f) Visual.localRotation = Visual.localRotation * Quaternion.Euler(0f, _poseNow.BodyYaw * w, 0f);
            // The head turn is stored in degrees too: the idle looks about until a strip says where the face points.
            if (Head != null) Head.localRotation = w > 0.001f ? Quaternion.Slerp(HeadBase, Quaternion.Euler(hPitch, hYaw, hRoll), w) : HeadBase;
            Visual.localPosition = new Vector3(0, y, z);
        }
    }

    public static class Actors
    {
        static Transform Limb(Transform parent, string n, Vector3 pivot)
        {
            var t = new GameObject(n).transform;
            t.SetParent(parent, false);
            t.localPosition = pivot;
            return t;
        }

        static Color Dark(Color c, float k) { return new Color(c.r * k, c.g * k, c.b * k, 1f); }

        /// A walking person with real proportions: legs with knees and boots, pelvis and belt, torso with optional plate,
        /// neck, head with eyes and hair or a helmet, arms with pauldrons, bracers and gloves.
        /// `tier` 0 cloth, 1 leather and plate pieces, 2 full plate with spikes. `helm`: 0 hair, 1 dome, 2 crested, 3 headband, 4 hood.
        public static GameObject Humanoid(string name, Color robe, Color trim, Color skin, float scale = 1f, bool rifle = false, int tier = 1, int helm = 0, Color? hair = null)
        {
            var root = new GameObject(name);
            var vis = new GameObject("Visual").transform;
            vis.SetParent(root.transform, false);
            var cloth = Art.Mat(robe, 0f, 0.25f);
            var pants = Art.Mat(Dark(robe, 0.62f), 0f, 0.2f);
            var leather = Art.Mat(new Color(0.30f, 0.20f, 0.13f), 0f, 0.3f);
            var metal = tier >= 1 ? Art.Metal(Color.Lerp(trim, new Color(0.72f, 0.74f, 0.78f), 0.55f)) : leather;
            var trimM = Art.Metal(trim, 0.5f, 0.6f);
            var skinM = Art.Mat(skin, 0f, 0.35f);
            var hairM = Art.Mat(hair ?? new Color(0.12f, 0.09f, 0.07f), 0f, 0.35f);

            // Legs: thigh, knee, shin, boot with cuff.
            var legL = Limb(vis, "LegL", new Vector3(-0.11f, 0.92f, 0)); var legR = Limb(vis, "LegR", new Vector3(0.11f, 0.92f, 0));
            foreach (var leg in new[] { legL, legR })
            {
                Art.Caps(leg, new Vector3(0, -0.22f, 0), new Vector3(0.17f, 0.24f, 0.17f), pants);
                Art.Ball(leg, new Vector3(0, -0.45f, 0.01f), new Vector3(0.13f, 0.13f, 0.13f), tier >= 1 ? metal : pants);
                Art.Caps(leg, new Vector3(0, -0.66f, 0), new Vector3(0.14f, 0.22f, 0.14f), pants);
                Art.Cyl(leg, new Vector3(0, -0.80f, 0), new Vector3(0.155f, 0.045f, 0.155f), leather);
                Art.Cube(leg, new Vector3(0, -0.88f, 0.05f), new Vector3(0.16f, 0.12f, 0.30f), tier >= 1 ? metal : leather);
            }
            // Pelvis, belt with buckle, front flap.
            Art.Cube(vis, new Vector3(0, 0.98f, 0), new Vector3(0.36f, 0.20f, 0.22f), pants);
            Art.Cube(vis, new Vector3(0, 1.07f, 0), new Vector3(0.38f, 0.06f, 0.24f), leather);
            Art.Cube(vis, new Vector3(0, 1.07f, 0.125f), new Vector3(0.08f, 0.07f, 0.02f), trimM);
            Art.Cube(vis, new Vector3(0, 0.80f, 0.12f), new Vector3(0.20f, 0.34f, 0.02f), cloth);
            // Torso.
            Art.Caps(vis, new Vector3(0, 1.31f, 0), new Vector3(0.34f, 0.30f, 0.22f), cloth);
            Art.Cyl(vis, new Vector3(0, 1.13f, 0), new Vector3(0.17f, 0.10f, 0.12f), cloth);
            if (tier >= 1)
            {
                Art.Cube(vis, new Vector3(0, 1.35f, 0.105f), new Vector3(0.33f, 0.30f, 0.06f), metal);
                Art.Cube(vis, new Vector3(0, 1.35f, 0.14f), new Vector3(0.07f, 0.26f, 0.015f), trimM);
            }
            if (tier >= 2) Art.Cube(vis, new Vector3(0, 1.13f, 0.105f), new Vector3(0.27f, 0.16f, 0.05f), metal);
            // Neck and head.
            Art.Cyl(vis, new Vector3(0, 1.57f, 0), new Vector3(0.065f, 0.05f, 0.065f), skinM);
            Art.Ball(vis, new Vector3(0, 1.80f, 0), new Vector3(0.22f, 0.25f, 0.23f), skinM);
            Art.Ball(vis, new Vector3(-0.07f, 1.82f, 0.19f), new Vector3(0.045f, 0.03f, 0.02f), Art.Mat(new Color(0.05f, 0.04f, 0.04f), 0f, 0.8f));
            Art.Ball(vis, new Vector3(0.07f, 1.82f, 0.19f), new Vector3(0.045f, 0.03f, 0.02f), Art.Mat(new Color(0.05f, 0.04f, 0.04f), 0f, 0.8f));
            Art.Cube(vis, new Vector3(0, 1.74f, 0.21f), new Vector3(0.05f, 0.04f, 0.02f), Art.Mat(Dark(skin, 0.85f)));
            switch (helm)
            {
                case 1: // dome helm with a brow band
                    Art.Ball(vis, new Vector3(0, 1.86f, -0.005f), new Vector3(0.255f, 0.20f, 0.265f), metal);
                    Art.Cube(vis, new Vector3(0, 1.80f, 0.01f), new Vector3(0.245f, 0.035f, 0.25f), trimM);
                    break;
                case 2: // crested helm
                    Art.Ball(vis, new Vector3(0, 1.86f, -0.005f), new Vector3(0.26f, 0.21f, 0.27f), metal);
                    Art.Cube(vis, new Vector3(0, 1.80f, 0.01f), new Vector3(0.25f, 0.035f, 0.255f), trimM);
                    Art.Pyramid(vis, new Vector3(0, 1.97f, -0.02f), 0.06f, 0.34f, 0.2f, Art.Mat(trim, 0.3f));
                    break;
                case 3: // headband over hair
                    Art.Ball(vis, new Vector3(0, 1.86f, -0.03f), new Vector3(0.235f, 0.18f, 0.25f), hairM);
                    Art.Cyl(vis, new Vector3(0, 1.88f, 0), new Vector3(0.235f, 0.02f, 0.245f), Art.Mat(trim, 0.2f));
                    break;
                case 4: // hood
                    Art.Ball(vis, new Vector3(0, 1.84f, -0.04f), new Vector3(0.28f, 0.27f, 0.29f), cloth);
                    Art.Pyramid(vis, new Vector3(0, 1.93f, -0.12f), 0.16f, 0.2f, 0.28f, cloth);
                    break;
                default: // hair
                    Art.Ball(vis, new Vector3(0, 1.86f, -0.03f), new Vector3(0.235f, 0.18f, 0.25f), hairM);
                    break;
            }
            // Arms: upper arm, elbow, forearm (bracer), glove; pauldron at the shoulder.
            var armL = Limb(vis, "ArmL", new Vector3(-0.27f, 1.47f, 0)); var armR = Limb(vis, "ArmR", new Vector3(0.27f, 1.47f, 0));
            foreach (var arm in new[] { armL, armR })
            {
                Art.Caps(arm, new Vector3(0, -0.19f, 0), new Vector3(0.11f, 0.19f, 0.11f), cloth);
                Art.Ball(arm, new Vector3(0, -0.37f, 0), new Vector3(0.09f, 0.09f, 0.09f), cloth);
                Art.Caps(arm, new Vector3(0, -0.52f, 0.02f), new Vector3(0.095f, 0.17f, 0.095f), tier >= 1 ? metal : cloth);
                Art.Ball(arm, new Vector3(0, -0.72f, 0.03f), new Vector3(0.10f, 0.10f, 0.10f), leather);
                if (tier >= 1) Art.Ball(arm, new Vector3(0, 0.02f, 0), new Vector3(0.20f, 0.12f, 0.20f), metal);
                if (tier >= 2) Art.Pyramid(arm, new Vector3(0, 0.07f, 0), 0.07f, 0.07f, 0.14f, trimM);
            }
            if (rifle)
            {
                var gun = Art.Cube(armR, new Vector3(0, -0.62f, 0.35f), new Vector3(0.12f, 0.14f, 1.0f), Art.Metal(Art.Bronze, 0.55f, 0.6f));
                Art.Ball(gun.transform, new Vector3(0, 0, 0.55f), new Vector3(1.2f, 1.1f, 0.3f), Art.Mat(Art.Crystal, 2.0f));
            }
            vis.localScale = new Vector3(1.22f, 1f, 1.12f); // sturdier build: the thin first pass looked like a robot
            root.transform.localScale = Vector3.one * scale * 0.93f;
            var a = root.AddComponent<ActorAnim>();
            a.Visual = vis; a.LegL = legL; a.LegR = legR; a.ArmL = armL; a.ArmR = armR;
            return root;
        }

        /// A player: a smooth-mesh body dressed from the server's look bytes (see Character).
        public static GameObject Player(bool me, byte cls, byte[] look, byte[] app = null)
        {
            return Character.Build(me, cls, look, true, 1f, true, app);
        }

        /// A friendly engineer turret (server kind 100).
        public static GameObject Turret()
        {
            var root = new GameObject("Turret");
            var vis = new GameObject("Visual").transform;
            vis.SetParent(root.transform, false);
            for (int i = 0; i < 3; i++)
            {
                float a = i * 120f * Mathf.Deg2Rad;
                Art.Cyl(vis, new Vector3(Mathf.Cos(a) * 0.3f, 0.3f, Mathf.Sin(a) * 0.3f), new Vector3(0.06f, 0.35f, 0.06f), Art.Mat(Art.Bronze, 0.1f), new Vector3(Mathf.Sin(a) * 25f, 0, -Mathf.Cos(a) * 25f));
            }
            var head = Art.Ball(vis, new Vector3(0, 0.8f, 0), new Vector3(0.5f, 0.4f, 0.5f), Art.Mat(Art.Bronze, 0.1f, 0.5f));
            head.AddComponent<Ambient>().Spin = 70f;
            Art.Cyl(head.transform, new Vector3(0, 0, 0.9f), new Vector3(0.18f, 0.9f, 0.18f), Art.Mat(Art.Crystal, 1.4f), new Vector3(90, 0, 0));
            Art.PointLight(vis, new Vector3(0, 1f, 0), Art.Crystal, 6f, 0.8f);
            return root;
        }

        /// A burning ground zone (server kind 101); `radius` in meters.
        public static GameObject ZoneFx(float radius)
        {
            var root = new GameObject("GroundZone");
            var ring = Art.Cyl(root.transform, new Vector3(0, 0.07f, 0), new Vector3(radius * 2f, 0.01f, radius * 2f), Art.Ghost(new Color(1f, 0.35f, 0.08f, 0.38f)));
            ring.AddComponent<Ambient>().PulseAmp = 0.04f;
            var edge = Art.Cyl(root.transform, new Vector3(0, 0.1f, 0), new Vector3(radius * 2f, 0.012f, radius * 2f), Art.Ghost(new Color(1f, 0.75f, 0.2f, 0.25f)));
            edge.AddComponent<Ambient>().Spin = 40f;
            for (int i = 0; i < 6; i++)
            {
                float a = i * 60f * Mathf.Deg2Rad;
                var f = Art.Ball(root.transform, new Vector3(Mathf.Cos(a) * radius * 0.6f, 0.4f, Mathf.Sin(a) * radius * 0.6f), new Vector3(0.5f, 0.9f, 0.5f), Art.Mat(new Color(1f, 0.5f, 0.12f), 2.0f));
                f.AddComponent<Ambient>().BobAmp = 0.2f;
            }
            Art.PointLight(root.transform, new Vector3(0, 1.2f, 0), new Color(1f, 0.5f, 0.2f), radius * 3f, 1.1f);
            return root;
        }

        // look bytes: head, upper, lower, gloves, boots, weapon, shield; bits 4-7 = set tier + 1, weapon type in bits 0-2
        static byte F(int fam) { return (byte)((fam / 2 + 1) << 4); }
        static byte FW(int fam, int wt) { return (byte)(((fam / 2 + 1) << 4) | (wt & 7)); }

        public static GameObject Npc(string name)
        {
            GameObject g;
            switch (name)
            {
                case "Dyah Adhisti": // Keeper of the Drowned Gate: Tarumanagara linen and a gold halo
                {
                    g = Character.Build(false, 1, new byte[] { F(1), F(1), F(1), 0, 0, 0, 0 }, false);
                    var head = g.transform.Find("Visual/Head");
                    Armor.Mk(head, MeshKit.Torus(0.17f, 0.012f, 24, 6), Art.Metal(Art.Gold, 0.8f, 0.95f), new Vector3(0, 0.0f, -0.12f), new Vector3(75, 0, 0));
                    break;
                }
                case "Nyai Sarimah": // trader of the Drowned Gate: linen and indigo, a wide satchel and a gold-trimmed cap
                {
                    g = Character.Build(false, 2, new byte[] { F(1), F(1), F(1), F(1), F(1), 0, 0 }, false);
                    var torso = g.transform.Find("Visual/Torso");
                    if (torso != null) { Armor.Mk(torso, MeshKit.RoundedBox(new Vector3(0.34f, 0.3f, 0.14f), 0.04f, 3), Art.Mat(new Color(0.55f, 0.36f, 0.18f), 0f, 0.3f), new Vector3(0, 0f, -0.2f)); Armor.Mk(torso, MeshKit.Torus(0.17f, 0.01f, 16, 5), Art.Metal(Art.Gold, 0.8f, 0.9f), new Vector3(0, 0.12f, 0.0f)); }
                    break;
                }
                case "Pande Rangga": // trader of the Ash Rim: a smith's apron, hammer and a pack of iron goods
                {
                    g = Character.Build(false, 4, new byte[] { 0, F(0), F(0), F(0), F(0), 0, 0 }, false, 1.05f);
                    var torso = g.transform.Find("Visual/Torso");
                    if (torso != null) { Armor.Mk(torso, MeshKit.RoundedBox(new Vector3(0.36f, 0.34f, 0.14f), 0.04f, 3), Art.Mat(new Color(0.3f, 0.2f, 0.14f), 0f, 0.3f), new Vector3(0, 0f, -0.2f)); Armor.Mk(torso, MeshKit.RoundedBox(new Vector3(0.3f, 0.34f, 0.03f), 0.01f, 2), Art.Mat(new Color(0.22f, 0.15f, 0.1f), 0f, 0.3f), new Vector3(0, -0.12f, 0.14f)); }
                    break;
                }
                case "Ki Wiraguna": // job master of the Houses: Majapahit gold over indigo, a staff-bearer's cap
                {
                    g = Character.Build(false, 3, new byte[] { F(5), F(5), F(3), F(3), F(3), 0, 0 }, false, 1.03f);
                    break;
                }
                case "Ibu Tarini": // job master of the Ash Rim: Gowa mail and a hornbill plume
                {
                    g = Character.Build(false, 4, new byte[] { F(4), F(4), F(4), F(2), F(4), 0, 0 }, false, 1.02f);
                    break;
                }
                case "Mahes": // reactor-wright of House Ardhana: bronze work clothes, crystal goggles
                {
                    g = Character.Build(false, 2, new byte[] { 0, F(3), F(1), F(3), F(3), FW(3, 5), 0 }, true);
                    var head = g.transform.Find("Visual/Head");
                    for (int sd = -1; sd <= 1; sd += 2) Armor.Mk(head, MeshKit.Torus(0.032f, 0.008f, 14, 6), Art.Mat(Art.Crystal, 1.6f, 0.9f), new Vector3(sd * 0.045f, 0.045f, 0.105f), new Vector3(90, 0, 0));
                    break;
                }
                case "Empu Wirasana": // orchardist: wide hat, green linen
                {
                    // No hair under the hat: his tufts used to sprout through the brim. The hat covers the crown
                    // the way a real wide-brimmed one does, so the head reads as shaven under it.
                    g = Character.Build(false, 1, new byte[] { 0, F(1), F(1), 0, 0, 0, 0 }, false, 0.97f, showHair: false);
                    var head = g.transform.Find("Visual/Head");
                    Armor.Mk(head, MeshKit.Lathe(new[] { new Vector2(0.26f, 0.07f), new Vector2(0.2f, 0.09f), new Vector2(0.12f, 0.12f), new Vector2(0.03f, 0.23f), new Vector2(0f, 0.235f) }, 20), Art.Mat(new Color(0.78f, 0.66f, 0.36f), 0f, 0.2f), Vector3.zero);
                    break;
                }
                case "Nakhoda Anggasena": // harbormaster: Sriwijaya naval coat
                {
                    g = Character.Build(false, 3, new byte[] { F(3), F(3), F(3), 0, F(3), 0, 0 }, false, 1.04f);
                    break;
                }
                case "Lintang": // Drifter: plain lancingan and a patched shirt
                    g = Character.Build(false, 2, new byte[] { 0, 0, F(1), 0, 0, 0, 0 }, false, 0.9f);
                    break;
                case "Juru Arsip Harsa": // archivist: Majapahit red-and-white, scroll
                {
                    g = Character.Build(false, 3, new byte[] { F(1), F(1), F(5), 0, 0, 0, 0 }, false);
                    var hand = g.transform.Find("Visual/ArmR/Fore");
                    Armor.Mk(hand, MeshKit.Lathe(new[] { new Vector2(0.03f, -0.2f), new Vector2(0.03f, 0.2f) }, 12), Art.Mat(Art.Cloth, 0f, 0.3f), new Vector3(0, -0.3f, 0.08f), new Vector3(0, 0, 90));
                    break;
                }
                case "Rakai Bhaswara": // Oath-keeper: bark jerkin, white band, an ember-tipped staff
                {
                    g = Character.Build(false, 4, new byte[] { 0, F(0), F(0), 0, 0, 0, 0 }, false, 1.02f);
                    var hand = g.transform.Find("Visual/ArmR/Fore");
                    Armor.Mk(hand, MeshKit.Lathe(new[] { new Vector2(0.022f, -0.9f), new Vector2(0.022f, 1.1f) }, 10), Art.Mat(Art.Wood, 0f, 0.3f), new Vector3(0, -0.3f, 0.05f));
                    var orb = Armor.Mk(hand, MeshKit.Lathe(new[] { new Vector2(0.001f, -0.06f), new Vector2(0.06f, 0f), new Vector2(0.001f, 0.06f) }, 12), Art.Mat(new Color(1f, 0.5f, 0.15f), 2f, 0.9f), new Vector3(0, 0.82f, 0.05f));
                    orb.AddComponent<Ambient>().Glow = Art.PointLight(orb.transform, Vector3.zero, new Color(1f, 0.55f, 0.2f), 7f, 0.9f);
                    var head = g.transform.Find("Visual/Head");
                    Armor.Mk(head, MeshKit.Torus(0.125f, 0.012f, 20, 6), Art.Mat(Color.white, 0f, 0.3f), new Vector3(0, 0.05f, 0));
                    break;
                }
                case "Wirakan": // warchief: hornbill-feather helm, Gowa mail, talawang shield
                {
                    g = Character.Build(false, 4, new byte[] { F(0), F(4), F(4), F(4), F(4), FW(4, 1), F(0) }, true, 1.14f);
                    break;
                }
                case "Pande Sutaka": // smith: heavy gauntlets, leather apron, hammer
                {
                    g = Character.Build(false, 5, new byte[] { 0, 0, F(2), F(2), F(2), FW(2, 4), 0 }, true, 1.04f);
                    var torso = g.transform.Find("Visual/Torso");
                    Armor.Mk(torso, MeshKit.RoundedBox(new Vector3(0.34f, 0.5f, 0.03f), 0.012f, 3), Art.Mat(new Color(0.18f, 0.12f, 0.09f), 0f, 0.3f), new Vector3(0, -0.12f, 0.13f));
                    break;
                }
                case "Pande Baskara": // trader of the ember post: Garudhar iron in a smith's apron
                {
                    g = Character.Build(false, 5, new byte[] { 0, 0, F(2), F(2), F(2), FW(2, 4), 0 }, true, 1.02f);
                    var torso = g.transform.Find("Visual/Torso");
                    if (torso != null) Armor.Mk(torso, MeshKit.RoundedBox(new Vector3(0.34f, 0.5f, 0.03f), 0.012f, 3), Art.Mat(new Color(0.18f, 0.12f, 0.09f), 0f, 0.3f), new Vector3(0, -0.12f, 0.13f));
                    break;
                }
                case "Jayanti": // glider: bark jerkin, folded wings
                {
                    g = Character.Build(false, 5, new byte[] { 0, F(0), F(2), 0, F(0), 0, 0 }, false, 0.96f);
                    var torso = g.transform.Find("Visual/Torso");
                    for (int sd = -1; sd <= 1; sd += 2)
                        Armor.Mk(torso, MeshKit.CurvedBlade(0.7f, 0.12f, sd * 0.12f, 0.4f), Art.Mat(new Color(0.78f, 0.38f, 0.2f), 0.2f, 0.4f), new Vector3(sd * 0.15f, 0.2f, -0.17f), new Vector3(165f, 0, sd * -12f));
                    break;
                }
                default:
                    g = Character.Build(false, 1, new byte[7], false);
                    break;
            }
            g.name = name;
            return g;
        }

        /// Mob shapes keyed by content mob kind (see content::MOB_*).
        public static GameObject Mob(ushort kind)
        {
            var built = Creatures.TryBuild(kind);
            if (built != null) return built;
            var root = new GameObject("Mob" + kind);
            var vis = new GameObject("Visual").transform;
            vis.SetParent(root.transform, false);
            var a = root.AddComponent<ActorAnim>();
            a.Visual = vis;
            switch (kind)
            {
                case 1: // Crystal Yuyu: a crab grown from crystal dust
                {
                    var shell = Art.Mat(new Color(0.30f, 0.78f, 0.74f), 0.7f, 0.7f);
                    Art.Ball(vis, new Vector3(0, 0.38f, 0), new Vector3(0.95f, 0.5f, 0.8f), shell);
                    Art.Ball(vis, new Vector3(-0.22f, 0.68f, 0.3f), new Vector3(0.14f, 0.14f, 0.14f), Art.Mat(Color.white, 1f));
                    Art.Ball(vis, new Vector3(0.22f, 0.68f, 0.3f), new Vector3(0.14f, 0.14f, 0.14f), Art.Mat(Color.white, 1f));
                    for (int s = -1; s <= 1; s += 2)
                    {
                        var claw = Limb(vis, s < 0 ? "ArmL" : "ArmR", new Vector3(s * 0.5f, 0.42f, 0.35f));
                        Art.Ball(claw, new Vector3(s * 0.2f, 0, 0.25f), new Vector3(0.3f, 0.22f, 0.4f), Art.Mat(new Color(0.9f, 0.5f, 0.35f), 0.3f));
                        if (s < 0) a.ArmL = claw; else a.ArmR = claw;
                        for (int l = 0; l < 3; l++) Art.Cyl(vis, new Vector3(s * 0.5f, 0.2f, -0.2f + l * 0.22f), new Vector3(0.05f, 0.22f, 0.05f), shell, new Vector3(0, 0, s * 65));
                    }
                    a.SwingDeg = 12f;
                    break;
                }
                case 2: // Cinder Hare (Garudhar tutorial)
                {
                    Art.Ball(vis, new Vector3(0, 0.4f, 0), new Vector3(0.6f, 0.55f, 0.9f), Art.Mat(new Color(0.35f, 0.3f, 0.3f), 0.1f));
                    Art.Ball(vis, new Vector3(0, 0.6f, 0.5f), new Vector3(0.38f, 0.38f, 0.4f), Art.Mat(new Color(0.4f, 0.34f, 0.32f)));
                    Art.Cyl(vis, new Vector3(-0.12f, 1.0f, 0.5f), new Vector3(0.07f, 0.25f, 0.07f), Art.Mat(new Color(1f, 0.5f, 0.2f), 1.3f));
                    Art.Cyl(vis, new Vector3(0.12f, 1.0f, 0.5f), new Vector3(0.07f, 0.25f, 0.07f), Art.Mat(new Color(1f, 0.5f, 0.2f), 1.3f));
                    break;
                }
                case 3: // Rusted Arca: a guard statue whose spirit went sour (dwarapala silhouette)
                {
                    var rust = Art.Mat(new Color(0.40f, 0.26f, 0.18f), 0f, 0.1f);
                    var rust2 = Art.Mat(new Color(0.30f, 0.22f, 0.18f), 0f, 0.1f);
                    var eye = Art.Mat(new Color(1f, 0.35f, 0.15f), 2.0f);
                    var legL = Limb(vis, "LegL", new Vector3(-0.35f, 1.0f, 0)); var legR = Limb(vis, "LegR", new Vector3(0.35f, 1.0f, 0));
                    Art.Cube(legL, new Vector3(0, -0.5f, 0), new Vector3(0.5f, 1.0f, 0.55f), rust2);
                    Art.Cube(legR, new Vector3(0, -0.5f, 0), new Vector3(0.5f, 1.0f, 0.55f), rust2);
                    Art.Cube(vis, new Vector3(0, 1.7f, 0), new Vector3(1.3f, 1.4f, 0.85f), rust);
                    Art.Cube(vis, new Vector3(0, 2.6f, 0), new Vector3(0.75f, 0.7f, 0.7f), rust2);
                    Art.Ball(vis, new Vector3(-0.17f, 2.65f, 0.34f), new Vector3(0.14f, 0.1f, 0.1f), eye);
                    Art.Ball(vis, new Vector3(0.17f, 2.65f, 0.34f), new Vector3(0.14f, 0.1f, 0.1f), eye);
                    Art.Pyramid(vis, new Vector3(0, 2.95f, 0), 0.9f, 0.9f, 0.5f, Art.Mat(Art.Bronze, 0.1f));
                    var armL = Limb(vis, "ArmL", new Vector3(-0.85f, 2.2f, 0)); var armR = Limb(vis, "ArmR", new Vector3(0.85f, 2.2f, 0));
                    Art.Cube(armL, new Vector3(0, -0.6f, 0), new Vector3(0.4f, 1.2f, 0.4f), rust);
                    Art.Cube(armR, new Vector3(0, -0.6f, 0), new Vector3(0.4f, 1.2f, 0.4f), rust);
                    Art.Cyl(armR, new Vector3(0, -1.2f, 0.5f), new Vector3(0.28f, 0.9f, 0.28f), Art.Mat(Art.DarkStone), new Vector3(70, 0, 0)); // gada club
                    a.LegL = legL; a.LegR = legR; a.ArmL = armL; a.ArmR = armR; a.SwingDeg = 18f;
                    break;
                }
                case 4: // Lattice Kunang: a freed penjaga fragment, a frightened firefly
                {
                    var core = Art.Ball(vis, new Vector3(0, 1.4f, 0), new Vector3(0.55f, 0.55f, 0.55f), Art.Mat(new Color(0.95f, 0.95f, 0.5f), 2.2f, 0.9f));
                    Art.Ball(vis, new Vector3(0, 1.4f, 0), new Vector3(1.2f, 1.2f, 1.2f), Art.Ghost(new Color(0.9f, 1f, 0.5f, 0.22f)));
                    for (int i = 0; i < 4; i++)
                    {
                        var arc = Art.Cyl(vis, new Vector3(0, 1.4f, 0), new Vector3(1.3f, 0.015f, 1.3f), Art.Mat(Art.Crystal, 1.5f), new Vector3(i * 45f, i * 30f, 0));
                        arc.AddComponent<Ambient>().Spin = 60f + i * 20f;
                    }
                    Art.PointLight(vis, new Vector3(0, 1.4f, 0), new Color(0.95f, 0.95f, 0.5f), 9f, 1.1f);
                    a.Bob = 0.28f;
                    break;
                }
                case 5: // Mangrove Todak: armoured fish, spear snout (the Singapura legend fish)
                {
                    var skin = Art.Mat(new Color(0.55f, 0.65f, 0.72f), 0.1f, 0.7f);
                    Art.Ball(vis, new Vector3(0, 0.55f, 0), new Vector3(0.7f, 0.7f, 2.2f), skin);
                    Art.Cyl(vis, new Vector3(0, 0.55f, 1.55f), new Vector3(0.09f, 0.9f, 0.09f), Art.Mat(new Color(0.85f, 0.85f, 0.9f), 0.3f, 0.8f), new Vector3(90, 0, 0));
                    Art.Cube(vis, new Vector3(0, 1.05f, -0.2f), new Vector3(0.05f, 0.5f, 0.9f), Art.Mat(new Color(0.3f, 0.5f, 0.6f)));
                    Art.Cube(vis, new Vector3(0, 0.55f, -1.2f), new Vector3(0.05f, 0.8f, 0.6f), Art.Mat(new Color(0.3f, 0.5f, 0.6f)));
                    Art.Ball(vis, new Vector3(-0.25f, 0.7f, 0.9f), new Vector3(0.12f, 0.12f, 0.12f), Art.Mat(Color.black));
                    Art.Ball(vis, new Vector3(0.25f, 0.7f, 0.9f), new Vector3(0.12f, 0.12f, 0.12f), Art.Mat(Color.black));
                    a.Bob = 0.12f;
                    break;
                }
                case 6: // Ardhana Deserter: a rogue engineer in Sriwijaya brass with a carbine
                {
                    var g = Character.Build(false, 1, new byte[] { F(3), F(3), F(1), F(3), F(3), FW(1, 3), 0 }, true, 1.04f);
                    g.transform.SetParent(vis, false);
                    var inner = g.GetComponent<ActorAnim>();
                    a.LegL = inner.LegL; a.LegR = inner.LegR; a.ArmL = inner.ArmL; a.ArmR = inner.ArmR;
                    Object.Destroy(inner);
                    break;
                }
                case 7: // Surveyor Sarwana: the camp's elite, in full Majapahit gold
                {
                    var g = Character.Build(false, 1, new byte[] { F(5), F(5), F(5), F(5), F(5), FW(5, 6), 0 }, true, 1.32f);
                    g.transform.SetParent(vis, false);
                    var inner = g.GetComponent<ActorAnim>();
                    a.LegL = inner.LegL; a.LegR = inner.LegR; a.ArmL = inner.ArmL; a.ArmR = inner.ArmR;
                    Object.Destroy(inner);
                    break;
                }
                case 8: // Dwadasa: the twelfth core, a scream bound in a ring
                {
                    // A faceted magenta heart with stone spurs, bound by two metal bands: the crystal is the prison, not a lamp.
                    var coreMat = Art.Mat(new Color(0.52f, 0.05f, 0.28f), 0.8f, 0.7f);
                    var core = Armor.Mk(vis, MeshKit.Facet(MeshKit.Lathe(new[]
                    {
                        new Vector2(0.001f, -0.95f), new Vector2(0.55f, -0.82f), new Vector2(0.86f, -0.30f),
                        new Vector2(0.95f, 0.18f), new Vector2(0.72f, 0.66f), new Vector2(0.32f, 0.90f), new Vector2(0.001f, 1f),
                    }, 8, 1f, "DwadasaCore")), coreMat, new Vector3(0, 4.2f, 0), Vector3.zero, 1.65f);
                    core.AddComponent<Ambient>().PulseAmp = 0.1f;
                    var beat = core.GetComponent<Ambient>(); beat.Phase = 0f; // the spurs below sway on the same beat
                    for (int i = 0; i < 8; i++)
                    {
                        float ang = i * 45f * Mathf.Deg2Rad;
                        var dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                        var spur = Armor.Mk(vis, MeshKit.TaperedCapsule(0.17f, 0.02f, 1.55f, 6, 1), Art.Mat(Art.DarkStone, 0f, 0.2f), new Vector3(dir.x * 1.55f, 4.2f, dir.z * 1.55f));
                        spur.transform.localRotation = Quaternion.FromToRotation(Vector3.down, dir);
                        // The stone spurs breathe with the core's pulse: a slow, circling tilt (~9 degrees) that reads
                        // as the prison flexing, not as the crystal's own bob.
                        var sway = spur.AddComponent<Ambient>(); sway.Phase = 0f; sway.BendAmp = 9f;
                    }
                    for (int i = 0; i < 2; i++)
                        Armor.Mk(vis, MeshKit.Torus(1.56f - i * 0.12f, 0.11f, 36, 5), Art.Mat(new Color(0.42f, 0.33f, 0.22f), 0.5f, 0.9f), new Vector3(0, 3.55f + i * 1.3f, 0), new Vector3(i == 0 ? 8f : -10f, 0, i == 0 ? 6f : -5f));
                    Art.PointLight(vis, new Vector3(0, 4.2f, 0), new Color(0.95f, 0.2f, 0.55f), 36f, 2.6f);
                    var ring = new GameObject("Ring").transform;
                    ring.SetParent(vis, false);
                    ring.localPosition = new Vector3(0, 4.2f, 0);
                    ring.gameObject.AddComponent<Ambient>().Spin = 35f;
                    for (int i = 0; i < 12; i++)
                    {
                        float ang = i * 30f * Mathf.Deg2Rad;
                        var seg = Ruins.Pillar(ring, new Vector3(Mathf.Cos(ang) * 4.6f, -1.2f, Mathf.Sin(ang) * 4.6f), false, i, Art.Mat(Art.DarkStone, 0f, 0.1f), Art.Mat(Art.Violet, 1.6f), 0.33f);
                    }
                    var ring2 = new GameObject("Ring2").transform;
                    ring2.SetParent(vis, false);
                    ring2.localPosition = new Vector3(0, 4.2f, 0);
                    ring2.localEulerAngles = new Vector3(70, 0, 0);
                    ring2.gameObject.AddComponent<Ambient>().Spin = -55f;
                    Armor.Mk(ring2, MeshKit.Torus(3.7f, 0.14f, 44, 6), Art.Mat(new Color(0.62f, 0.12f, 0.60f), 1.15f), Vector3.zero, Vector3.zero);
                    for (int i = 0; i < 8; i++)
                    {
                        float ang = i * 45f * Mathf.Deg2Rad;
                        Armor.Mk(ring2, MeshKit.RoundedBox(new Vector3(0.34f, 0.16f, 0.10f), 0.03f), Art.Mat(Art.Violet, 1.4f), new Vector3(Mathf.Cos(ang) * 3.7f, 0f, Mathf.Sin(ang) * 3.7f), new Vector3(0, -ang * Mathf.Rad2Deg, 0));
                    }
                    a.Bob = 0.35f;
                    break;
                }
                case 9: // Ash Strider: long-legged runner bird
                {
                    var feather = Art.Mat(new Color(0.42f, 0.38f, 0.36f), 0f, 0.2f);
                    var legL = Limb(vis, "LegL", new Vector3(-0.2f, 1.3f, 0)); var legR = Limb(vis, "LegR", new Vector3(0.2f, 1.3f, 0));
                    Art.Cyl(legL, new Vector3(0, -0.65f, 0), new Vector3(0.07f, 0.65f, 0.07f), Art.Mat(new Color(0.25f, 0.2f, 0.18f)));
                    Art.Cyl(legR, new Vector3(0, -0.65f, 0), new Vector3(0.07f, 0.65f, 0.07f), Art.Mat(new Color(0.25f, 0.2f, 0.18f)));
                    Art.Ball(vis, new Vector3(0, 1.5f, 0), new Vector3(0.7f, 0.65f, 1.1f), feather);
                    Art.Cyl(vis, new Vector3(0, 2.1f, 0.45f), new Vector3(0.1f, 0.5f, 0.1f), feather, new Vector3(25, 0, 0));
                    Art.Ball(vis, new Vector3(0, 2.6f, 0.7f), new Vector3(0.28f, 0.26f, 0.34f), feather);
                    Art.Pyramid(vis, new Vector3(0, 2.52f, 0.9f), 0.12f, 0.12f, 0.4f, Art.Mat(new Color(0.9f, 0.7f, 0.2f)), 0).transform.localRotation = Quaternion.Euler(90, 0, 0);
                    for (int c = 0; c < 3; c++) Art.Cube(vis, new Vector3(0, 2.8f + c * 0.05f, 0.55f - c * 0.12f), new Vector3(0.05f, 0.35f, 0.06f), Art.Mat(new Color(1f, 0.45f, 0.1f), 1.3f), new Vector3(-20 - c * 15, 0, 0));
                    a.LegL = legL; a.LegR = legR; a.SwingDeg = 38f;
                    break;
                }
                case 10: // Slag Imp: a small cracked-rock gremlin lobbing molten slag
                {
                    var rock = Art.Mat(new Color(0.16f, 0.14f, 0.15f), 0f, 0.05f);
                    var crack = Art.Mat(new Color(1f, 0.4f, 0.08f), 2.0f);
                    Art.Ball(vis, new Vector3(0, 0.6f, 0), new Vector3(0.7f, 0.8f, 0.6f), rock);
                    Art.Ball(vis, new Vector3(0, 1.15f, 0.05f), new Vector3(0.45f, 0.4f, 0.4f), rock);
                    Art.Cube(vis, new Vector3(0, 0.65f, 0.31f), new Vector3(0.06f, 0.55f, 0.02f), crack, new Vector3(0, 0, 15));
                    Art.Ball(vis, new Vector3(-0.11f, 1.18f, 0.25f), new Vector3(0.1f, 0.08f, 0.06f), crack);
                    Art.Ball(vis, new Vector3(0.11f, 1.18f, 0.25f), new Vector3(0.1f, 0.08f, 0.06f), crack);
                    Art.Pyramid(vis, new Vector3(-0.17f, 1.3f, 0), 0.12f, 0.12f, 0.3f, rock, 0);
                    Art.Pyramid(vis, new Vector3(0.17f, 1.3f, 0), 0.12f, 0.12f, 0.3f, rock, 0);
                    var armR = Limb(vis, "ArmR", new Vector3(0.42f, 0.9f, 0));
                    Art.Ball(armR, new Vector3(0, -0.2f, 0.3f), new Vector3(0.3f, 0.3f, 0.3f), crack).AddComponent<Ambient>().PulseAmp = 0.15f;
                    a.ArmR = armR;
                    Art.PointLight(vis, new Vector3(0, 0.8f, 0), new Color(1f, 0.5f, 0.15f), 5f, 0.6f);
                    a.Bob = 0.06f;
                    break;
                }
                case 11: // Magma Boar: armoured beast with lava veins and glowing tusks
                {
                    var hide = Art.Mat(new Color(0.20f, 0.15f, 0.14f), 0f, 0.05f);
                    var lava = Art.Mat(new Color(1f, 0.42f, 0.08f), 1.8f);
                    Art.Ball(vis, new Vector3(0, 0.85f, 0), new Vector3(1.1f, 1.0f, 1.7f), hide);
                    Art.Ball(vis, new Vector3(0, 0.9f, 1.0f), new Vector3(0.7f, 0.65f, 0.7f), hide);
                    Art.Cube(vis, new Vector3(0, 1.4f, -0.1f), new Vector3(0.12f, 0.06f, 1.4f), lava);
                    for (int sd = -1; sd <= 1; sd += 2)
                    {
                        Art.Cyl(vis, new Vector3(sd * 0.28f, 0.7f, 1.35f), new Vector3(0.07f, 0.32f, 0.07f), lava, new Vector3(-70, sd * 10, sd * 25));
                        Art.Ball(vis, new Vector3(sd * 0.2f, 1.08f, 1.28f), new Vector3(0.09f, 0.09f, 0.09f), lava);
                    }
                    var legL = Limb(vis, "LegL", new Vector3(-0.4f, 0.55f, 0.5f)); var legR = Limb(vis, "LegR", new Vector3(0.4f, 0.55f, 0.5f));
                    Art.Cyl(legL, new Vector3(0, -0.28f, 0), new Vector3(0.18f, 0.28f, 0.18f), hide);
                    Art.Cyl(legR, new Vector3(0, -0.28f, 0), new Vector3(0.18f, 0.28f, 0.18f), hide);
                    a.LegL = legL; a.LegR = legR; a.SwingDeg = 30f;
                    break;
                }
                case 12: // Rebel Clansman: Kutai rattan and feathers with a mandau
                case 13: // Arya Wiradana, the duelist: Gowa mail under a Kutai feather helm
                {
                    bool duelist = kind == 13;
                    var g = Character.Build(false, 4, duelist ? new byte[] { F(0), F(4), F(4), F(4), F(2), FW(4, 1), F(0) } : new byte[] { F(0), F(0), F(0), F(0), 0, 0, F(0) }, true, duelist ? 1.2f : 1.06f);
                    g.transform.SetParent(vis, false);
                    var inner = g.GetComponent<ActorAnim>();
                    a.LegL = inner.LegL; a.LegR = inner.LegR; a.ArmL = inner.ArmL; a.ArmR = inner.ArmR;
                    Object.Destroy(inner);
                    break;
                }
                case 14: // Slag Colossus: a hulking rock golem with a molten core
                {
                    var rock = Art.Mat(new Color(0.15f, 0.13f, 0.14f), 0f, 0.05f);
                    var lava = Art.Mat(new Color(1f, 0.38f, 0.06f), 2.2f);
                    var legL = Limb(vis, "LegL", new Vector3(-1.1f, 2.4f, 0)); var legR = Limb(vis, "LegR", new Vector3(1.1f, 2.4f, 0));
                    Art.Cube(legL, new Vector3(0, -1.2f, 0), new Vector3(1.4f, 2.4f, 1.5f), rock);
                    Art.Cube(legR, new Vector3(0, -1.2f, 0), new Vector3(1.4f, 2.4f, 1.5f), rock);
                    Art.Cube(vis, new Vector3(0, 4.0f, 0), new Vector3(3.6f, 3.2f, 2.4f), rock);
                    var core = Art.Ball(vis, new Vector3(0, 4.1f, 1.15f), new Vector3(1.2f, 1.2f, 0.5f), lava);
                    core.AddComponent<Ambient>().PulseAmp = 0.12f;
                    Art.Cube(vis, new Vector3(0, 6.0f, 0.1f), new Vector3(1.7f, 1.3f, 1.6f), rock);
                    Art.Ball(vis, new Vector3(-0.4f, 6.1f, 0.85f), new Vector3(0.3f, 0.18f, 0.1f), lava);
                    Art.Ball(vis, new Vector3(0.4f, 6.1f, 0.85f), new Vector3(0.3f, 0.18f, 0.1f), lava);
                    for (int sd = -1; sd <= 1; sd += 2)
                        Art.Pyramid(vis, new Vector3(sd * 0.7f, 6.6f, 0), 0.5f, 0.5f, 1.1f, rock, 0);
                    var armL = Limb(vis, "ArmL", new Vector3(-2.2f, 5.0f, 0)); var armR = Limb(vis, "ArmR", new Vector3(2.2f, 5.0f, 0));
                    Art.Cube(armL, new Vector3(0, -1.6f, 0.3f), new Vector3(1.2f, 3.2f, 1.2f), rock);
                    Art.Cube(armR, new Vector3(0, -1.6f, 0.3f), new Vector3(1.2f, 3.2f, 1.2f), rock);
                    Art.Cube(armL, new Vector3(0, -3.4f, 0.4f), new Vector3(1.7f, 1.4f, 1.7f), rock);
                    Art.Cube(armR, new Vector3(0, -3.4f, 0.4f), new Vector3(1.7f, 1.4f, 1.7f), rock);
                    Art.PointLight(vis, new Vector3(0, 4f, 2f), new Color(1f, 0.45f, 0.12f), 40f, 2.2f);
                    a.LegL = legL; a.LegR = legR; a.ArmL = armL; a.ArmR = armR; a.SwingDeg = 14f;
                    break;
                }
                default:
                    Art.Ball(vis, new Vector3(0, 0.6f, 0), new Vector3(1f, 1f, 1f), Art.Mat(Color.magenta, 0.5f));
                    break;
            }
            return root;
        }

        /// Scale each mob kind so the big ones read as big.
        public static float MobScale(ushort kind)
        {
            switch (kind)
            {
                case 8: return 1.5f;   // Dwadasa's ring
                default: return 1f;    // meshes are built at their final size
            }
        }
    }
}
