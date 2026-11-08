using UnityEngine;

namespace Lemurian
{
    /// Breathes life into a hanging garment mesh: the hem drifts in and out on a slow travelling wave while
    /// the waist stays put. Used on skirts and kains so a standing NPC is not a statue. Vertices only; the
    /// wave is 1-2 cm, small enough that stale normals do not show.
    ///
    /// The idle wave alone leaves a walking figure wearing a cone of stone, so the hem also lags against the
    /// wearer's motion: the faster he moves, the further the cloth trails behind (and lifts a little), then it
    /// settles back as he stops. Velocity is measured on the actor's root, not this mesh, because the pelvis
    /// pivot swings with the gait and would report the stride as travel.
    public sealed class ClothSway : MonoBehaviour
    {
        public float Amp = 0.014f;    // radial drift at the hem, metres
        public float Speed = 1.3f;
        public float Waves = 2.2f;    // crests around the hem
        public float Trailing = 0.011f;  // metres of hem lag per metre-per-second of travel
        public bool All;              // move the whole mesh instead of fading in from the waist (a hem band riding the skirt)

        Mesh _m;
        Vector3[] _base;
        float _h = 1f;
        float _phase;
        float _t;
        Transform _root;
        Vector3 _last;
        Vector3 _vel;                 // smoothed travel, in this mesh's local axes, m/s

        void Start()
        {
            var mf = GetComponent<MeshFilter>();
            if (mf == null) { enabled = false; return; }
            _m = mf.mesh;
            _base = _m.vertices;
            if (_base.Length == 0) { enabled = false; return; }
            _m.MarkDynamic();
            float min = float.MaxValue, max = float.MinValue;
            foreach (var v in _base) { min = Mathf.Min(min, v.y); max = Mathf.Max(max, v.y); }
            _h = Mathf.Max(0.02f, max - min);
            Vector3 w = transform.position;
            _phase = w.x * 0.8f + w.z * 1.1f;
            for (var p = transform.parent; p != null; p = p.parent)
                if (p.GetComponent<ActorAnim>() != null) { _root = p; break; }
            if (_root == null) _root = transform;
            _last = _root.position;
        }

        void Update()
        {
            if (_base == null) return;
            _t += Time.deltaTime;
            var rp = _root.position;
            var dv = rp - _last;
            _last = rp;
            dv.y = 0f;
            var want = transform.InverseTransformDirection(dv / Mathf.Max(0.0001f, Time.deltaTime));
            _vel = Vector3.Lerp(_vel, want, 1f - Mathf.Exp(-8f * Time.deltaTime));
            // The hem cannot trail further than its own length, or the skirt detaches from the waist.
            var lag = new Vector3(-_vel.x, 0f, -_vel.z) * Trailing;
            if (lag.magnitude > 0.06f) lag = lag.normalized * 0.06f;
            float lift = Mathf.Min(0.02f, _vel.magnitude * 0.004f);
            var v = _m.vertices;
            for (int i = 0; i < v.Length; i++)
            {
                var b = _base[i];
                float k = All ? 1f : Mathf.Clamp01(-b.y / _h);
                if (k <= 0.02f) { v[i] = b; continue; }
                k *= k;
                float th = Mathf.Atan2(b.z, b.x);
                float radial = Mathf.Sqrt(b.x * b.x + b.z * b.z);
                if (radial < 1e-4f) { v[i] = b; continue; }
                // Two waves, one running round the hem and one breathing, so the cloth never looks driven by a fan.
                float w = (Mathf.Sin(_t * Speed + _phase + th * Waves) * 0.7f
                         + Mathf.Sin(_t * Speed * 0.63f + _phase * 1.7f) * 0.3f) * Amp * k;
                float f = 1f + w / radial;
                v[i] = new Vector3(b.x * f, b.y + lift * k, b.z * f) + lag * k;
            }
            _m.vertices = v;
        }
    }
}
