using UnityEngine;

namespace Lemurian
{
    /// Attack animation and effects of the two-handed weapons. The weapon rig moves in front of the body and both hands follow it;
    /// at the strike moment of each type an effect fires (muzzle flash and bolt, slash trail, shockwave, arrow, staff burst).
    public static class WeaponFx
    {
        static Vfx _vfx; static Sfx _sfx;
        static readonly string[] WSound = { "w_knife", "w_sword", "w_bow", "w_gun", "w_mace", "w_staff", "w_spear", "w_special" };

        // moment (0..1 of the attack) at which each type hits: sword, bow, gun, mace, staff
        static float HitAt(int wt) { switch (wt) { case 0: return 0.4f; case 6: return 0.4f; case 1: return 0.55f; case 2: return 0.42f; case 3: return 0.26f; case 4: return 0.62f; case 7: return 0.56f; default: return 0.48f; } }

        static float Sm(float a, float b, float t) { return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t)); }

        public static void Idle(WeaponRig r) { if (r.Trail != null) r.Trail.emitting = false; ShowArrow(r, false); }

        /// The nocked arrow rides the string: it appears once the draw takes up and is gone at the loose.
        static void ShowArrow(WeaponRig r, bool on)
        {
            if (r.Arrow == null) return;
            if (r.Arrow.gameObject.activeSelf != on) r.Arrow.gameObject.SetActive(on);
        }

        public static void Pose(ActorAnim anim, WeaponRig r, float t, float prevT)
        {
            Vector3 dp = Vector3.zero, de = Vector3.zero, absPos = Vector3.zero; Quaternion absRot = Quaternion.identity; bool abs = false;
            switch (r.WType)
            {
                case 0: // knife: draw back to the hip, then drive the point straight out level with the chest
                {
                    float w = Sm(0f, 0.22f, t), c = Sm(0.22f, 0.4f, t), rcv = Sm(0.62f, 1f, t);
                    float ext = Mathf.Lerp(-0.14f * w, 0.34f, c) * (1f - rcv);   // negative = pulled back, positive = thrust
                    float level = c * (1f - rcv);                                // tip drops from the carry onto the line of the stab
                    dp = new Vector3(0, 0.02f * level, ext);
                    de = new Vector3(26f * level, 0, 0);   // base carry is 64°: another 26° lays the blade level, point forward
                    break;
                }
                case 1: // sword, from the side carry: lift over the right shoulder, cut diagonally down across the body, settle back
                {
                    float w = Sm(0f, 0.35f, t), c = Sm(0.35f, 0.62f, t), rcv = Sm(0.7f, 1f, t);
                    var restDir = new Vector3(0.12f, -0.72f, -0.68f); var restPos = r.BasePos;
                    var upDir = new Vector3(0.35f, 0.85f, -0.4f); var upPos = new Vector3(0.32f, 1.38f, -0.18f);
                    var endDir = new Vector3(-0.45f, -0.55f, 0.7f); var endPos = new Vector3(-0.08f, 0.95f, 0.48f);
                    var dir = Vector3.Slerp(Vector3.Slerp(restDir, upDir, w), endDir, c); dir = Vector3.Slerp(dir, restDir, rcv);
                    var pos = Vector3.Lerp(Vector3.Lerp(restPos, upPos, w), endPos, c); pos = Vector3.Lerp(pos, restPos, rcv);
                    absPos = pos; absRot = Quaternion.FromToRotation(Vector3.up, dir.normalized); abs = true;
                    break;
                }
                case 6: // spear: pull the point back, then a long thrust
                {
                    float w = Sm(0f, 0.25f, t), c = Sm(0.25f, 0.42f, t), rcv = Sm(0.62f, 1f, t);
                    dp = new Vector3(0, 0, Mathf.Lerp(-0.08f * w, 0.24f, c)) * (1f - rcv);
                    de = new Vector3(Mathf.Lerp(8f * w, -14f, c) * (1f - rcv), 0, 0);
                    break;
                }
                case 4: // mace: raise high, slam down
                {
                    float w = Sm(0f, 0.45f, t), c = Sm(0.45f, 0.7f, t), rcv = Sm(0.78f, 1f, t);
                    float pitch = Mathf.Lerp(-70f * w, 62f, c);
                    de = new Vector3(pitch * (1f - rcv), 0, 0);
                    dp = new Vector3(0, Mathf.Lerp(0.18f * w, -0.08f, c) * (1f - rcv), Mathf.Lerp(-0.04f * w, 0.16f, c) * (1f - rcv));
                    break;
                }
                case 3: // gun: sharp recoil at the shot
                {
                    float k = Mathf.Exp(-Mathf.Abs(t - 0.28f) * 14f) * (t > 0.24f ? 1f : Sm(0f, 0.24f, t));
                    dp = new Vector3(0, 0.012f * k, -0.085f * k); de = new Vector3(-7f * k, 0, 0);
                    break;
                }
                case 2: // bow: draw the string back, hold, release
                {
                    float d = Sm(0f, 0.38f, t) * (1f - Sm(0.42f, 0.5f, t));
                    r.GripR.localPosition = r.GripRBase + new Vector3(0, 0, -0.22f * d);
                    dp = new Vector3(0, 0, -0.02f * d);
                    ShowArrow(r, d > 0.2f);   // nocked from a fifth of the draw, gone at the loose
                    break;
                }
                case 7: // special: raise the relic square overhead and cleave straight down the centre line
                {
                    float w = Sm(0f, 0.42f, t), c = Sm(0.42f, 0.56f, t), rcv = Sm(0.74f, 1f, t);
                    var restDir = new Vector3(0.1f, -0.7f, -0.7f); var restPos = r.BasePos;
                    var upDir = new Vector3(0.05f, 0.55f, -0.83f); var upPos = new Vector3(0.05f, 1.48f, -0.18f);
                    var endDir = new Vector3(0.02f, -0.4f, 0.92f); var endPos = new Vector3(0f, 0.9f, 0.52f);
                    var dir = Vector3.Slerp(Vector3.Slerp(restDir, upDir, w), endDir, c); dir = Vector3.Slerp(dir, restDir, rcv);
                    var pos = Vector3.Lerp(Vector3.Lerp(restPos, upPos, w), endPos, c); pos = Vector3.Lerp(pos, restPos, rcv);
                    absPos = pos; absRot = Quaternion.FromToRotation(Vector3.up, dir.normalized); abs = true;
                    break;
                }
                default: // staff: raise, thrust
                {
                    float w = Sm(0f, 0.3f, t), c = Sm(0.3f, 0.52f, t), rcv = Sm(0.7f, 1f, t);
                    de = new Vector3(Mathf.Lerp(-22f * w, 26f, c) * (1f - rcv), 0, 0);
                    dp = new Vector3(0, 0.1f * w, Mathf.Lerp(0f, 0.24f, c)) * (1f - rcv);
                    break;
                }
            }
            if (abs) { r.Root.localPosition = absPos; r.Root.localRotation = absRot; }
            else
            {
                r.Root.localPosition = r.BasePos + dp;
                r.Root.localRotation = Quaternion.Euler(de) * Quaternion.Euler(r.BaseEuler);   // swing in the character frame: pitch = over the shoulder and down, whatever the rest tilt
            }
            float hit = HitAt(r.WType);
            if (r.Trail != null) r.Trail.emitting = (r.WType == 1 || r.WType == 4 || r.WType == 6 || r.WType == 7) && t > hit - 0.2f && t < hit + 0.12f;
            if (prevT >= 0f && prevT < hit && t >= hit) Fire(anim, r);
        }

        // moment (0..1 of the cast) at which the spell lets go, chosen so it leaves at the weapon's own extension
        static float ReleaseAt(int wt) { switch (wt) { case 3: return 0.42f; case 0: return 0.46f; case 2: return 0.5f; case 6: return 0.5f; case 1: return 0.58f; case 4: return 0.6f; case 7: return 0.56f; default: return 0.6f; } }

        /// A cast in the weapon's own language: a knife flicks, a sword cuts down, a bow draws and looses, a gun
        /// levels and fires, a mace slams, a spear thrusts, a staff sweeps overhead. The spell leaves at the moment
        /// each of those reaches full extension. The hands are solved onto the grips every frame by the rig.
        public static void Cast(ActorAnim anim, WeaponRig r, float t, float prevT, int school)
        {
            float rel = ReleaseAt(r.WType);
            Vector3 dp = Vector3.zero, de = Vector3.zero, absPos = Vector3.zero; Quaternion absRot = Quaternion.identity; bool abs = false;
            switch (r.WType)
            {
                case 0: // knife: gather at the guard, then a quick forward jab as the spell lets go
                {
                    float w = Sm(0f, 0.3f, t), c = Sm(0.3f, rel, t), rcv = Sm(0.62f, 1f, t);
                    float j = Mathf.Lerp(0.1f * w, 1f, c) * (1f - rcv);
                    dp = new Vector3(0, 0.02f * j, 0.28f * j); de = new Vector3(-11f * j, 0, 0);
                    break;
                }
                case 1: // sword: raise over the shoulder, cut down through the release, settle
                {
                    float w = Sm(0f, 0.36f, t), c = Sm(0.36f, rel + 0.04f, t), rcv = Sm(0.76f, 1f, t);
                    var restDir = new Vector3(0.12f, -0.72f, -0.68f); var restPos = r.BasePos;
                    var upDir = new Vector3(0.18f, 0.9f, -0.4f); var upPos = new Vector3(0.3f, 1.46f, -0.12f);
                    var endDir = new Vector3(-0.4f, -0.45f, 0.8f); var endPos = new Vector3(-0.04f, 0.98f, 0.5f);
                    var dir = Vector3.Slerp(Vector3.Slerp(restDir, upDir, w), endDir, c); dir = Vector3.Slerp(dir, restDir, rcv);
                    var pos = Vector3.Lerp(Vector3.Lerp(restPos, upPos, w), endPos, c); pos = Vector3.Lerp(pos, restPos, rcv);
                    absPos = pos; absRot = Quaternion.FromToRotation(Vector3.up, dir.normalized); abs = true;
                    break;
                }
                case 2: // bow: level the bow and draw the string as the spell gathers, loose it on the release
                {
                    float aim = Sm(0f, 0.32f, t), rcv = Sm(0.64f, 1f, t);
                    float draw = Sm(0.1f, 0.44f, t) * (1f - Sm(0.46f, 0.54f, t));
                    r.GripR.localPosition = r.GripRBase + new Vector3(0, 0, -0.26f * draw);
                    float hold = aim * (1f - rcv);
                    dp = new Vector3(0f, 0.06f * hold, 0.04f * hold);
                    de = new Vector3(-14f * hold, 0, 0);
                    break;
                }
                case 3: // gun: bring the piece up level, fire on the release, then kick back
                {
                    float up = Sm(0f, 0.3f, t), rcv = Sm(0.56f, 1f, t);
                    float kick = Mathf.Exp(-Mathf.Abs(t - rel) * 16f) * (t > rel - 0.03f ? 1f : 0f);
                    float raise = up * (1f - rcv);
                    dp = new Vector3(0, 0.08f * raise, 0.05f * raise - 0.09f * kick);
                    de = new Vector3(-5f * raise + 9f * kick, 0, 0);
                    break;
                }
                case 4: // mace: raise high, slam down through the release
                {
                    float w = Sm(0f, 0.4f, t), c = Sm(0.4f, rel, t), rcv = Sm(0.78f, 1f, t);
                    float pitch = Mathf.Lerp(-80f * w, 66f, c);
                    de = new Vector3(pitch * (1f - rcv), 0, 0);
                    dp = new Vector3(0, Mathf.Lerp(0.2f * w, -0.1f, c) * (1f - rcv), Mathf.Lerp(-0.04f * w, 0.18f, c) * (1f - rcv));
                    break;
                }
                case 6: // spear: pull the point back as the spell gathers, then a long thrust
                {
                    float w = Sm(0f, 0.3f, t), c = Sm(0.3f, rel, t), rcv = Sm(0.66f, 1f, t);
                    dp = new Vector3(0, 0, Mathf.Lerp(-0.12f * w, 0.3f, c)) * (1f - rcv);
                    de = new Vector3(Mathf.Lerp(9f * w, -16f, c) * (1f - rcv), 0, 0);
                    break;
                }
                case 7: // special: gather the relic overhead as the spell builds, then cleave it down on the release
                {
                    float w = Sm(0f, 0.4f, t), c = Sm(0.4f, rel, t), rcv = Sm(0.76f, 1f, t);
                    var restPos = r.BasePos;
                    var upPos = new Vector3(0.05f, 1.5f, -0.16f);
                    var relPos = new Vector3(0f, 0.92f, 0.52f);
                    var pos = Vector3.Lerp(Vector3.Lerp(restPos, upPos, w), relPos, c); pos = Vector3.Lerp(pos, restPos, rcv);
                    var dir = Vector3.Slerp(Vector3.Slerp(new Vector3(0.1f, -0.7f, -0.7f), new Vector3(0.04f, 0.6f, -0.8f), w), new Vector3(0.02f, -0.4f, 0.92f), c);
                    dir = Vector3.Slerp(dir, Vector3.up, rcv);
                    absPos = pos; absRot = Quaternion.FromToRotation(Vector3.up, dir.normalized); abs = true;
                    break;
                }
                default: // staff: raise overhead, sweep forward, settle
                {
                    float up = Sm(0f, 0.45f, t), rl = Sm(0.45f, rel, t), back = Sm(0.72f, 1f, t);
                    var restPos = r.BasePos;
                    var upPos = new Vector3(0.04f, 1.52f, -0.12f);
                    var relPos = new Vector3(0.04f, 1.06f, 0.44f);
                    var pos = Vector3.Lerp(Vector3.Lerp(restPos, upPos, up), relPos, rl);
                    pos = Vector3.Lerp(pos, restPos, back);
                    var upDir = new Vector3(0.06f, 0.30f, -0.95f);
                    var relDir = new Vector3(0.04f, 0.35f, 0.94f);
                    var dir = Vector3.Slerp(Vector3.Slerp(Vector3.up, upDir, up), relDir, rl);
                    dir = Vector3.Slerp(dir, Vector3.up, back);
                    absPos = pos; absRot = Quaternion.FromToRotation(Vector3.up, dir.normalized); abs = true;
                    break;
                }
            }
            if (abs) { r.Root.localPosition = absPos; r.Root.localRotation = absRot; }
            else
            {
                r.Root.localPosition = r.BasePos + dp;
                r.Root.localRotation = Quaternion.Euler(de) * Quaternion.Euler(r.BaseEuler);
            }
            if (r.Trail != null) r.Trail.emitting = false;
            if (prevT >= 0f && prevT < rel && t >= rel) CastFire(anim, r, school);
        }

        /// The moment the spell leaves the weapon, marked in that weapon's own way: a bolt down a barrel, an arrow
        /// line off the string, a driven point off a spear, a cut arc off a sword, a ground shock under a mace, a
        /// tight spark off a knife, a bloom off a staff. The colour still follows the spell's school and people.
        static void CastFire(ActorAnim anim, WeaponRig r, int school)
        {
            if (_vfx == null) _vfx = Object.FindFirstObjectByType<Vfx>();
            if (_vfx == null) return;
            bool mend = school < 0, heavy = school >= 3;
            Color c = mend ? new Color(0.45f, 1f, 0.55f)
                : r.Atlantean ? new Color(0.3f, 0.95f, 1f) : new Color(1f, 0.55f, 0.15f);
            var fwd = anim.transform.forward;
            var at = r.Tip != null ? r.Tip.position : r.Root.position + fwd * 0.5f;
            if (mend)
            {
                _vfx.Burst(at, c, 8, 2.2f);
                _vfx.RingPulse(at + Vector3.down * 0.6f, c, 2.6f, 0.55f);
                return;
            }
            switch (r.WType)
            {
                case 3: // gun: the spell leaves down the barrel as a bolt, with a muzzle flash
                {
                    var m = r.Muzzle != null ? r.Muzzle.position : r.Root.position + fwd * 0.6f;
                    _vfx.Burst(m, c, heavy ? 22 : 14, heavy ? 4.5f : 3.5f);
                    _vfx.Zap(m, m + fwd * (heavy ? 16f : 12f), c, 0.07f, 0.14f);
                    Flash(m, c, heavy ? 3.6f : 3f, 0.1f);
                    break;
                }
                case 2: // bow: the spell is loosed down the arrow line
                {
                    var o = r.GripL != null ? r.GripL.position : at;
                    _vfx.Zap(o, o + fwd * 16f, Color.Lerp(c, Color.white, 0.45f), 0.05f, 0.16f);
                    _vfx.Burst(o, c, heavy ? 14 : 8, 2.4f);
                    break;
                }
                case 6: // spear: a driven point of spellfire off the tip
                    _vfx.Burst(at, c, heavy ? 18 : 12, 3.6f);
                    _vfx.Zap(at, at + fwd * (heavy ? 8f : 5f), c, 0.08f, 0.14f);
                    Flash(at, c, 2.8f, 0.1f);
                    break;
                case 1: // sword: the cut leaves a bright arc across the body
                    _vfx.Burst(at, c, heavy ? 18 : 12, 4f);
                    _vfx.Zap(at - Vector3.right * 0.4f + Vector3.up * 0.3f, at + Vector3.right * 0.4f - Vector3.up * 0.3f, Color.Lerp(c, Color.white, 0.25f), 0.07f, 0.12f);
                    Flash(at, c, 3f, 0.12f);
                    break;
                case 4: // mace: the head drives the spell into the ground line
                {
                    var g = anim.transform.position + fwd * 1.0f + Vector3.up * 0.05f;
                    _vfx.RingPulse(g, c, heavy ? 3.2f : 2.6f, 0.5f);
                    _vfx.Burst(g, c, heavy ? 22 : 14, 4.2f);
                    Flash(g, c, 2.8f, 0.1f);
                    break;
                }
                case 0: // knife: a tight point of spellfire
                    _vfx.Burst(at, c, heavy ? 12 : 8, 3f);
                    Flash(at, c, 2f, 0.08f);
                    break;
                case 7: // special: the relic cleaves the spell into the ground ahead
                {
                    var g = anim.transform.position + fwd * 1.2f + Vector3.up * 0.05f;
                    _vfx.Burst(at, c, heavy ? 24 : 16, heavy ? 5f : 4f);
                    _vfx.Zap(at, g, Color.Lerp(c, Color.white, 0.4f), 0.1f, 0.16f);
                    _vfx.RingPulse(g, c, heavy ? 3.6f : 3f, 0.55f);
                    Flash(g, c, 3.4f, 0.14f);
                    break;
                }
                default: // staff: the stone blooms and the spell sweeps forward
                    _vfx.Burst(at, c, heavy ? 18 : 14, heavy ? 4.5f : 3.5f);
                    _vfx.RingPulse(at, c, 2.6f, 0.5f);
                    Flash(at, c, 3.6f, 0.16f);
                    break;
            }
        }

        static void Fire(ActorAnim anim, WeaponRig r)
        {
            if (_vfx == null) _vfx = Object.FindFirstObjectByType<Vfx>();
            if (_vfx == null) return;
            Color c = r.Atlantean ? new Color(0.3f, 0.95f, 1f) : new Color(1f, 0.55f, 0.15f);
            var fwd = anim.transform.forward;
            if (_sfx == null) _sfx = Object.FindFirstObjectByType<Sfx>();
            if (_sfx != null) _sfx.Play(WSound[Mathf.Clamp(r.WType, 0, 7)], 0.7f);
            switch (r.WType)
            {
                case 3: // muzzle flash, a bolt down the barrel
                {
                    var m = r.Muzzle != null ? r.Muzzle.position : r.Root.position + fwd * 0.6f;
                    bool big = r.Root.Find("Weapon/Launcher") != null;
                    _vfx.Burst(m, c, big ? 22 : 10, big ? 4.5f : 3f);
                    if (big) _vfx.RingPulse(m, c, 2.2f, 0.4f);
                    _vfx.Zap(m, m + fwd * 14f, c, big ? 0.1f : 0.05f, 0.14f);
                    Flash(m, c, 3.5f, 0.09f);
                    break;
                }
                case 2: // the arrow leaves the string
                {
                    var anchor = anim.SocketOf(AttachSocket.WeaponTip);
                    var o = (anchor != null ? anchor.position : r.GripL.position) + fwd * 0.1f;
                    _vfx.Zap(o, o + fwd * 16f, Color.Lerp(c, Color.white, 0.5f), 0.04f, 0.16f);
                    _vfx.Burst(o, c, 6, 2f);
                    break;
                }
                case 6: // spear: the point flares and a short bolt leaves it
                    if (r.Tip != null) { _vfx.Burst(r.Tip.position, c, 12, 3.5f); _vfx.Zap(r.Tip.position, r.Tip.position + fwd * 4f, c, 0.07f, 0.12f); Flash(r.Tip.position, c, 2.6f, 0.09f); }
                    break;
                case 0: // knife: a spark at the point
                    if (r.Tip != null) { _vfx.Burst(r.Tip.position, c, 6, 3f); Flash(r.Tip.position, c, 1.6f, 0.07f); }
                    break;
                case 1: // sword: a spark where the cut ends
                    if (r.Tip != null) { _vfx.Burst(r.Tip.position, c, 8, 3.5f); Flash(r.Tip.position, c, 2.2f, 0.08f); }
                    break;
                case 7: // special: the relic drives into the ground line ahead
                    if (r.Tip != null) { var g = anim.transform.position + fwd * 1.1f + Vector3.up * 0.05f; _vfx.Zap(r.Tip.position, g, c, 0.08f, 0.14f); _vfx.RingPulse(g, c, 3.4f, 0.55f); _vfx.Burst(g, c, 18, 4.5f); Flash(g, c, 3.2f, 0.12f); }
                    break;
                case 4: // mace: the head meets the ground
                    if (r.Tip != null) { var g = anim.transform.position + fwd * 1.0f + Vector3.up * 0.05f; _vfx.RingPulse(g, c, 3f, 0.5f); _vfx.Burst(g, c, 14, 4f); Flash(g, c, 2.5f, 0.1f); }
                    break;
                default: // staff: the stone flares
                    if (r.Tip != null) { _vfx.Burst(r.Tip.position, c, 12, 3f); _vfx.RingPulse(r.Tip.position, c, 2f, 0.5f); Flash(r.Tip.position, c, 3f, 0.14f); }
                    break;
            }
        }

        /// The victim's side of a blow. Fire() is what leaves the weapon; this is what the body takes, so each weapon
        /// leaves a different mark: a cut streak, a driven point, a ground shock, a bloom of spellfire.
        public static void Impact(Vector3 at, int wt, bool atlantean, bool kill)
        {
            if (_vfx == null) _vfx = Object.FindFirstObjectByType<Vfx>();
            if (_vfx == null) return;
            Color c = kill ? new Color(1f, 0.8f, 0.3f) : atlantean ? new Color(0.5f, 1f, 0.95f) : new Color(1f, 0.62f, 0.28f);
            switch (wt)
            {
                case 1: // sword: the edge drags a streak across the body and throws sparks
                    _vfx.Zap(at - Vector3.right * 0.42f + Vector3.up * 0.32f, at + Vector3.right * 0.42f - Vector3.up * 0.32f, Color.Lerp(c, Color.white, 0.25f), 0.06f, 0.12f);
                    _vfx.Burst(at, c, kill ? 16 : 8, 3.6f); Flash(at, c, 2.2f, 0.07f);
                    break;
                case 2: // arrow: a small hard point of impact, no flash
                    _vfx.Burst(at, c, kill ? 10 : 5, 2.2f);
                    break;
                case 3: // gun: a heavy burst of lit gas and a flat shock
                    _vfx.Burst(at, c, kill ? 20 : 12, 4.2f); _vfx.RingPulse(at, c, 1.6f, 0.3f); Flash(at, c, 2.6f, 0.08f);
                    break;
                case 4: // mace: the ground takes the blow as much as the body
                    _vfx.RingPulse(at - Vector3.up * 0.7f, c, kill ? 3f : 2.2f, 0.45f);
                    _vfx.Burst(at, c, kill ? 22 : 12, 4.5f); Flash(at, c, 2.8f, 0.1f);
                    break;
                case 5: // staff: spellfire blooms out of the struck body
                    _vfx.Burst(at, c, kill ? 18 : 9, 2.8f); _vfx.RingPulse(at, c, 1.8f, 0.45f); Flash(at, c, 3f, 0.12f);
                    break;
                case 6: // spear: a narrow pierce, sparks driven through the line of the thrust
                    _vfx.Zap(at - Vector3.forward * 0.5f, at, c, 0.05f, 0.1f);
                    _vfx.Burst(at, c, kill ? 14 : 7, 3.4f);
                    break;
                case 7: // special: a relic blow lands as a wide shock with a bright core
                    _vfx.RingPulse(at - Vector3.up * 0.5f, c, kill ? 3.4f : 2.6f, 0.5f);
                    _vfx.Burst(at, c, kill ? 24 : 13, 4.8f); Flash(at, c, 3.2f, 0.12f);
                    break;
                default: // knife: quick and small
                    _vfx.Burst(at, c, kill ? 10 : 4, 2.6f); Flash(at, c, 1.5f, 0.06f);
                    break;
            }
        }

        static void Flash(Vector3 at, Color c, float intensity, float life)
        {
            var g = new GameObject("WeaponFlash"); g.transform.position = at;
            var l = g.AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.intensity = intensity; l.range = 6f; l.shadows = LightShadows.None;
            Object.Destroy(g, life);
        }
    }
}
