using UnityEngine;

namespace Lemurian
{
    /// An NPC turns its head to watch the player standing near it. Faces that blink but stare past you still read
    /// as statues; a slow head turn of up to forty degrees is the cheapest sign that somebody is home. Only the
    /// head pivot moves, and it eases back to its own posture once the player walks off.
    public sealed class Gaze : MonoBehaviour
    {
        public static Transform Player;

        public float Range = 5.5f;
        const float MaxYaw = 40f, MaxPitch = 16f;

        Transform _head;
        Quaternion _base;
        ActorAnim _anim;

        void Start()
        {
            // The procedural body hangs its head pivot off Visual; its gait keeps a slow idle look-around in
            // ActorAnim.HeadBase, and this turn is laid on top of that posture rather than replacing it.
            _head = transform.Find("Visual/Head");
            if (_head != null) _base = _head.localRotation;
            _anim = GetComponent<ActorAnim>();
        }

        void LateUpdate()
        {
            if (_head == null) return;
            var want = _anim != null ? _anim.HeadBase : _base;
            if (Player != null)
            {
                // Aim at the chest rather than the root: the root sits at the feet, and looking down at it would
                // drop every NPC's chin to the floor.
                var aim = Player.position + Vector3.up * 1.45f;
                var to = aim - _head.position;
                float d = to.magnitude;
                if (d > 0.05f && d < Range)
                {
                    var local = transform.InverseTransformDirection(to);
                    // Beyond the shoulders the neck would have to twist like an owl; past that he keeps his own view.
                    if (local.z > -0.15f)
                    {
                        float yaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -MaxYaw, MaxYaw);
                        float flat = Mathf.Sqrt(local.x * local.x + local.z * local.z);
                        float pitch = Mathf.Clamp(-Mathf.Atan2(local.y, flat) * Mathf.Rad2Deg, -MaxPitch, MaxPitch);
                        want = want * Quaternion.Euler(pitch, yaw, 0f);
                    }
                }
            }
            // Ease in and out at the same rate; a constant speed would snap at the far end of the turn.
            _head.localRotation = Quaternion.Slerp(_head.localRotation, want, 1f - Mathf.Exp(-5f * Time.deltaTime));
        }
    }
}
