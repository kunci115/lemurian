using UnityEngine;

namespace Lemurian
{
    /// The visible Penjaga: a small light that circles one shoulder, pale ice for Dwadasa and ember for Bara.
    /// Rank only changes size and brightness (Mendengar, Menetap, Bernama); the server decides when the companion
    /// exists at all, and the client shows exactly what `SpiritAura` says. Nothing here is a combat entity.
    public sealed class SpiritWisp : MonoBehaviour
    {
        const uint Dwadasa = 9206, Bara = 9308;
        static readonly Color Ice = new Color(0.55f, 0.88f, 1f);
        static readonly Color Ember = new Color(1f, 0.48f, 0.18f);

        uint _vessel;
        byte _rank;
        Transform _root;
        Transform[] _motes = new Transform[0];
        MeshRenderer _haloR, _coreR;
        Material _coreM, _haloM, _moteM;
        float _phase;

        /// Sets the companion for this character. Vessel 0 (or rank 0) hides it; everything else is display only.
        public void Set(uint vessel, byte rank)
        {
            if (vessel == 0 || rank == 0)
            {
                _vessel = 0;
                _rank = 0;
                if (_root != null) _root.gameObject.SetActive(false);
                return;
            }
            bool same = vessel == _vessel && rank == _rank && _root != null;
            _vessel = vessel;
            _rank = rank;
            if (!same) { if (_root == null) Build(); Apply(); }
            _root.gameObject.SetActive(true);
        }

        void Build()
        {
            _root = new GameObject("SpiritWisp").transform;
            _root.SetParent(transform, false);
            _root.localPosition = new Vector3(-0.3f, 1.4f, 0f);
            _coreM = new Material(Art.Ghost(Color.white));
            _haloM = new Material(Art.Ghost(Color.white));
            _moteM = new Material(Art.Ghost(Color.white));
            _haloR = Art.Ball(_root, Vector3.zero, Vector3.one * 0.2f, _haloM).GetComponent<MeshRenderer>();
            _coreR = Art.Ball(_root, Vector3.zero, Vector3.one * 0.09f, _coreM).GetComponent<MeshRenderer>();
            _motes = new Transform[3];
            for (int i = 0; i < _motes.Length; i++)
                _motes[i] = Art.Ball(_root, Vector3.zero, Vector3.one * 0.035f, _moteM).transform;
            _haloR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _coreR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _haloR.receiveShadows = _coreR.receiveShadows = false;
            _phase = Random.Range(0f, 6.28f);
        }

        void Apply()
        {
            if (_root == null) return;
            Color c = _vessel == Bara ? Ember : Ice;
            float k = Scale;
            float a = _rank >= 5 ? 0.3f : _rank >= 3 ? 0.22f : 0.16f;
            _coreM.color = new Color(Mathf.Min(1f, c.r + 0.35f), Mathf.Min(1f, c.g + 0.35f), Mathf.Min(1f, c.b + 0.35f), 0.95f);
            _haloM.color = new Color(c.r, c.g, c.b, a);
            _moteM.color = new Color(c.r, c.g, c.b, Mathf.Min(1f, a * 1.7f));
            _coreR.transform.localScale = Vector3.one * (0.09f * k);
            _haloR.transform.localScale = Vector3.one * (0.2f * k);
            for (int i = 0; i < _motes.Length; i++) _motes[i].localScale = Vector3.one * (0.035f * k);
        }

        float Scale { get { return _rank >= 5 ? 1.25f : _rank >= 3 ? 1f : 0.8f; } }

        void Update()
        {
            if (_root == null || _rank == 0 || !_root.gameObject.activeSelf) return;
            float t = Time.time + _phase;
            _root.localPosition = new Vector3(-0.3f, 1.4f + Mathf.Sin(t * 1.1f) * 0.05f, 0f);
            float orbit = 0.16f * Scale;
            for (int i = 0; i < _motes.Length; i++)
            {
                float a = t * (0.9f + 0.12f * i) + i * Mathf.PI * 2f / _motes.Length;
                _motes[i].localPosition = new Vector3(Mathf.Cos(a) * orbit, Mathf.Sin(a * 1.7f) * 0.06f, Mathf.Sin(a) * orbit);
            }
            float pulse = 1f + 0.09f * Mathf.Sin(t * 3.2f);
            _haloR.transform.localScale = Vector3.one * (0.2f * Scale * pulse);
        }

        void OnDestroy()
        {
            if (Application.isPlaying)
            {
                Destroy(_coreM);
                Destroy(_haloM);
                Destroy(_moteM);
            }
            else
            {
                DestroyImmediate(_coreM);
                DestroyImmediate(_haloM);
                DestroyImmediate(_moteM);
            }
        }
    }
}
