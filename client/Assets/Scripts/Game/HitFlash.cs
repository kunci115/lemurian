using UnityEngine;

namespace Lemurian
{
    /// A body takes a blow and its surfaces flash toward white for a fraction of a second, then fade back. The
    /// damage number and the flinch tell you a blow landed; colour tells you where. Every renderer of the actor is
    /// tinted through a property block, so the shared materials are never touched and the rest of the cast is not
    /// lit up with the victim.
    public sealed class HitFlash : MonoBehaviour
    {
        public float Peak = 0.9f;    // how far toward white the surfaces go, 0..1
        public float Life = 0.16f;   // seconds from full flash back to the original colour

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");

        Renderer[] _rs;
        Color[] _base;
        bool[] _hasBase, _hasColor;
        MaterialPropertyBlock _mpb;
        float _t = 1f;

        /// Flash the actor owning `go`, adding the driver on first use so every call site does not have to carry it.
        public static void Fire(GameObject go, float peak = 0.75f, float life = 0.16f)
        {
            if (go == null) return;
            var f = go.GetComponent<HitFlash>();
            if (f == null) f = go.AddComponent<HitFlash>();
            f.Peak = peak;
            f.Life = life;
            f._t = 0f;
        }

        void Start()
        {
            // Captured once, the first time this body is struck: the cast does not change shape after it is built.
            _rs = GetComponentsInChildren<Renderer>(true);
            _base = new Color[_rs.Length];
            _hasBase = new bool[_rs.Length];
            _hasColor = new bool[_rs.Length];
            _mpb = new MaterialPropertyBlock();
            for (int i = 0; i < _rs.Length; i++)
            {
                var m = _rs[i] != null ? _rs[i].sharedMaterial : null;
                // URP Lit names its tint _BaseColor; MToon and the older lit shaders use _Color.
                _hasBase[i] = m != null && m.HasProperty(BaseColor);
                _hasColor[i] = m != null && m.HasProperty(ColorId);
                _base[i] = _hasBase[i] ? m.GetColor(BaseColor) : _hasColor[i] ? m.GetColor(ColorId) : Color.white;
            }
        }

        void LateUpdate()
        {
            if (_t >= 1f || _rs == null) return;
            _t = Mathf.Min(1f, _t + Time.deltaTime / Mathf.Max(0.01f, Life));
            bool end = _t >= 1f;
            // Squared falloff: the blow snaps in bright and lets go quickly instead of glowing for the whole life.
            float k = (1f - _t) * (1f - _t) * Peak;
            for (int i = 0; i < _rs.Length; i++)
            {
                var r = _rs[i];
                if (r == null) continue;
                if (end) { r.SetPropertyBlock(null); continue; }
                var c = Color.Lerp(_base[i], new Color(1f, 0.97f, 0.92f), k);
                _mpb.Clear();
                if (_hasBase[i]) _mpb.SetColor(BaseColor, c);
                if (_hasColor[i]) _mpb.SetColor(ColorId, c);
                r.SetPropertyBlock(_mpb);
            }
        }
    }
}
