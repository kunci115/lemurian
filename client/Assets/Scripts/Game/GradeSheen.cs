using UnityEngine;

namespace Lemurian
{
    /// Attunement sheen for another character: two slow turning rings of Vein light under the feet, brighter and
    /// whiter as the best worn grade climbs (D silver-blue, C gold, B amber, A white-gold). The grade glow is an
    /// additive layer, never extra armour geometry; the same rule holds here. Zero to one grade keeps it hidden.
    /// The client learns grades from `ServerMsg::Grades` (self) and `ServerMsg::PlayerGrades` (others).
    public sealed class GradeSheen : MonoBehaviour
    {
        static readonly Color[] Tint =
        {
            Color.white, Color.white,
            new Color(0.72f, 0.84f, 1f),    // +2..+3  D
            new Color(0.72f, 0.84f, 1f),
            new Color(1f, 0.82f, 0.38f),    // +4..+5  C
            new Color(1f, 0.82f, 0.38f),
            new Color(1f, 0.62f, 0.2f),     // +6      B
            new Color(1f, 0.95f, 0.74f),    // +7      A
        };
        static readonly float[] Alpha = { 0f, 0f, 0.2f, 0.22f, 0.28f, 0.3f, 0.36f, 0.44f };
        static readonly float[] Spin = { 0f, 0f, 14f, 16f, 20f, 22f, 26f, 30f };

        int _grade = -1;
        Transform _outer, _inner;
        MeshRenderer _outerR, _innerR;
        float _pulseEnd = -1f;
        bool _pulseOk, _wasPulsing;

        /// Sets the best worn grade (0..7). Rebuilds only when the shown grade changes.
        public void Set(int grade)
        {
            grade = Mathf.Clamp(grade, 0, 7);
            if (grade == _grade) return;
            _grade = grade;
            if (grade < 2) { if (_outer != null) _outer.gameObject.SetActive(false); if (_inner != null) _inner.gameObject.SetActive(false); return; }
            if (_outer == null) Build();
            Apply();
            _outer.gameObject.SetActive(true);
            _inner.gameObject.SetActive(true);
        }

        /// A brighter flare for a held note (ok) or a red gutter for a snapped one. Only meaningful at grade 2+.
        public void Pulse(bool ok, int grade)
        {
            grade = Mathf.Clamp(grade, 0, 7);
            if (grade < 2) return;
            if (_outer == null || grade != _grade) Set(grade);
            _pulseOk = ok;
            _pulseEnd = Time.time + (ok ? 0.7f : 0.5f);
            _outer.gameObject.SetActive(true);
            _inner.gameObject.SetActive(true);
            Apply();
        }

        void Apply()
        {
            if (_outer == null) return;
            var c = Tint[_grade];
            float a = Alpha[_grade];
            if (Time.time < _pulseEnd)
            {
                if (_pulseOk) { c = new Color(1f, 0.97f, 0.85f); a = Mathf.Min(0.8f, a + 0.35f); }
                else { c = new Color(1f, 0.35f, 0.25f); a = Mathf.Min(0.7f, a + 0.2f); }
            }
            _outerR.sharedMaterial = Art.Ghost(new Color(c.r, c.g, c.b, a));
            _innerR.sharedMaterial = Art.Ghost(new Color(1f, 1f, 1f, a * 0.6f));
            _outer.localScale = Vector3.one * (1f + 0.05f * Mathf.Max(0, _grade - 2));
        }

        void Build()
        {
            _outer = new GameObject("GradeSheen").transform; _outer.SetParent(transform, false);
            _outer.localPosition = new Vector3(0, 0.022f, 0);
            _outerR = Ring(_outer, 0.5f, 0.545f);
            _inner = new GameObject("GradeSheenInner").transform; _inner.SetParent(transform, false);
            _inner.localPosition = new Vector3(0, 0.02f, 0);
            _innerR = Ring(_inner, 0.4f, 0.425f);
        }

        static MeshRenderer Ring(Transform parent, float r0, float r1)
        {
            var go = new GameObject("Ring");
            go.transform.SetParent(parent, false);
            var mesh = MeshKit.Lathe(new[] { new Vector2(r0, 0f), new Vector2(r1, 0f) }, 40, 1f, "GradeRing");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return mr;
        }

        void Update()
        {
            if (_grade < 2 || _outer == null) return;
            float t = Time.time;
            _outer.localRotation = Quaternion.Euler(0, t * Spin[_grade], 0);
            _inner.localRotation = Quaternion.Euler(0, -t * Spin[_grade] * 1.6f, 0);
            bool pulsing = t < _pulseEnd;
            if (pulsing)
            {
                float k = 1f + 0.18f * Mathf.Sin((_pulseEnd - t) * 40f);
                _outer.localScale = Vector3.one * k * (1f + 0.05f * Mathf.Max(0, _grade - 2));
            }
            if (_wasPulsing && !pulsing) Apply();
            _wasPulsing = pulsing;
        }
    }
}
