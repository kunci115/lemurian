using UnityEngine;

namespace Lemurian
{
    /// Distance culling for decorative scatter. A palm is two dozen separate pieces and a world holds
    /// hundreds of plants, so the far side of the island would still submit every frond to the renderer
    /// list. This switches a whole plant off past `Far` distance and back on inside `Near`, checking a few
    /// times a second with a per-plant offset so the grove does not all flip on the same frame.
    /// The hysteresis band matters: a plant sitting exactly on the line would otherwise strobe.
    public sealed class FarCull : MonoBehaviour
    {
        public float Near = 95f;    // metres: decoration is always on inside this
        public float Far = 165f;    // metres: decoration can sleep beyond this

        Renderer[] _parts;
        bool _visible = true;
        float _next;

        void Update()
        {
            // The plant's pieces are attached after this component, so the renderer list is gathered on the
            // first frame rather than in Awake: by then the whole palm, crown and coconuts exist.
            if (_parts == null)
            {
                _parts = GetComponentsInChildren<Renderer>(true);
                if (_parts.Length == 0) { _parts = null; return; }
            }

            float now = Time.unscaledTime;
            if (now < _next) return;
            // Spread the checks across frames: a hundred plants all testing the camera on one frame is a spike.
            // The per-plant offset comes from its position, so it is stable and needs no id lookup.
            float phase = Mathf.Abs(transform.position.x * 7f + transform.position.z * 13f);
            _next = now + 0.25f + (phase % 8f) * 0.03f;

            var cam = Camera.main;
            if (cam == null) return;
            float d = (cam.transform.position - transform.position).sqrMagnitude;
            bool on = _visible ? d < Far * Far : d < Near * Near;
            if (on == _visible) return;

            _visible = on;
            for (int i = 0; i < _parts.Length; i++)
                if (_parts[i] != null) _parts[i].enabled = on;
        }

        void OnDisable()
        {
            if (_parts == null || _visible) return;
            _visible = true;
            for (int i = 0; i < _parts.Length; i++)
                if (_parts[i] != null) _parts[i].enabled = true;
        }
    }
}
