using UnityEngine;

namespace Lemurian
{
    /// A slow, per-plant sway for foliage: the piece rocks a couple of degrees around its base on two
    /// offset sine waves, so a still frame can be a still and a moving one reads as sea wind. Each plant
    /// gets its own phase from its position, so a grove does not pulse in unison.
    public sealed class Wind : MonoBehaviour
    {
        public float Amp = 2.4f;          // degrees
        public float Speed = 0.9f;        // radians per second on the base wave
        public float Phase;

        Quaternion _rest;
        float _t;

        void Start()
        {
            _rest = transform.localRotation;
            // Phase from world position: deterministic, and neighbours fall out of step.
            Vector3 w = transform.position;
            Phase = (w.x * 0.37f + w.z * 0.61f) % (Mathf.PI * 2f);
        }

        void Update()
        {
            _t += Time.deltaTime;
            float a = Mathf.Sin(_t * Speed + Phase) * 0.7f + Mathf.Sin(_t * Speed * 2.37f + Phase * 1.7f) * 0.3f;
            float b = Mathf.Cos(_t * Speed * 0.83f + Phase * 0.6f);
            transform.localRotation = _rest * Quaternion.Euler(a * Amp * 0.55f, 0f, b * Amp);
        }
    }
}
