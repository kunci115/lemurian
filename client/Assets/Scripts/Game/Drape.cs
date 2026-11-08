using UnityEngine;

namespace Lemurian
{
    /// A hanging strip -- a headcloth's tail, a kain's side panel -- drifts across its own width while the pin
    /// end stays put. `ClothSway` breathes a skirt outward; a narrow strip needs a sideways lilt instead, or it
    /// reads as a board strapped to the body. Vertices only: the drift is about 2 cm at the tip, so stale normals
    /// do not show. Like the skirt, the tip lags behind the wearer once he walks.
    public sealed class Drape : MonoBehaviour
    {
        public float Amp = 0.02f;      // sideways drift at the tip, metres
        public float Speed = 1.6f;
        public float Flutter = 2.8f;   // crests down the strip, so the middle lags the tip a little
        public float Cross = 0.35f;    // how much of the drift also swings front-to-back
        public float Trailing = 0.016f;  // metres of tip lag per metre-per-second of travel

        Mesh _m;
        Vector3[] _base;
        float _top, _h = 1f;
        float _phase;
        float _t;
        Transform _root;
        Vector3 _last;
        Vector3 _vel;                  // smoothed travel, in this mesh's local axes, m/s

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
            _top = max;
            _h = Mathf.Max(0.03f, max - min);
            Vector3 w = transform.position;
            _phase = w.x * 0.7f + w.z * 1.3f;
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
            // A loose strip may swing half as far as it is long, but no further or it leaves the body.
            var lag = new Vector3(-_vel.x, 0f, -_vel.z) * Trailing;
            if (lag.magnitude > 0.08f) lag = lag.normalized * 0.08f;
            var v = _m.vertices;
            for (int i = 0; i < v.Length; i++)
            {
                var b = _base[i];
                float k = Mathf.Clamp01((_top - b.y) / _h);
                if (k <= 0.04f) { v[i] = b; continue; }
                k *= k; // the pin end holds, the tip carries most of the motion
                float s = (Mathf.Sin(_t * Speed + _phase + k * Flutter) * 0.75f
                         + Mathf.Sin(_t * Speed * 0.57f + _phase * 1.9f) * 0.25f) * Amp * k;
                v[i] = new Vector3(b.x + s, b.y, b.z + s * Cross) + lag * k;
            }
            _m.vertices = v;
        }
    }
}
