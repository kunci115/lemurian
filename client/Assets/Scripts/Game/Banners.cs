using UnityEngine;

namespace Lemurian
{
    /// Plaza banners on turned timber poles: a lit cloth sheet that flexes in the wind, a gilt finial,
    /// crossbar tassels and pole bands. Purely decorative; they mark the avenues around the hub.
    public static class Banners
    {
        public static void Build(Transform parent)
        {
            var wood = Art.Mat(new Color(0.30f, 0.21f, 0.13f), 0f, 0.12f);
            var gold = Art.Metal(Art.Gold, 0.5f, 0.62f);
            var cloths = new[]
            {
                Art.Mat(new Color(0.16f, 0.40f, 0.46f), 0.04f, 0.28f),   // Atlantean teal
                Art.Mat(new Color(0.60f, 0.20f, 0.15f), 0.04f, 0.28f),   // Garudhar crimson
                Art.Mat(new Color(0.74f, 0.60f, 0.26f), 0.04f, 0.26f)    // festival ochre
            };
            // Spots on the avenue ring, clear of the roads, the stall and the gate steps.
            var spots = new[]
            {
                new Vector4(7.6f, 10.4f, -28f, 0f),
                new Vector4(-8.2f, 10.1f, 24f, 1f),
                new Vector4(10.8f, -5.6f, -118f, 2f),
                new Vector4(-10.4f, -6.2f, 112f, 0f),
                new Vector4(2.2f, 13.4f, 4f, 1f)
            };
            foreach (var s in spots)
            {
                var t = new GameObject("Banner").transform;
                t.SetParent(parent, false);
                t.position = new Vector3(s.x, Ground.Y(s.x, s.y), s.y);
                t.localEulerAngles = new Vector3(0f, s.z, 0f);
                Ruins.Post(t, Vector3.zero, 4.25f, 0.072f, wood);
                for (int k = 0; k < 3; k++)
                    Art.Cyl(t, new Vector3(0f, 0.5f + k * 1.15f, 0f), new Vector3(0.18f, 0.035f, 0.18f), gold);
                Art.Ball(t, new Vector3(0f, 4.36f, 0f), Vector3.one * 0.16f, gold);
                Armor.Mk(t, MeshKit.RoundedBox(new Vector3(1.02f, 0.065f, 0.065f), 0.018f), wood,
                    new Vector3(0.48f, 4.10f, 0f), Vector3.zero);
                for (int e = 0; e <= 1; e++)
                    Art.Ball(t, new Vector3(e == 0 ? -0.02f : 0.99f, 4.10f, 0f), Vector3.one * 0.085f, gold);
                var sheet = Armor.Mk(t, MeshKit.Banner(0.88f, 2.10f, 8, 6), cloths[(int)s.w], new Vector3(0.1f, 4.00f, 0f), Vector3.zero);
                var wave = sheet.AddComponent<BannerWave>();
                wave.Amp = 0.16f;
                wave.Speed = 2.2f;
                wave.Phase = s.x * 0.7f + s.y * 1.3f;
            }
        }
    }

    /// Flexes a banner mesh: each column of the sheet swings a little further than the one inside it,
    /// with the hoist end pinned, and two waves at different rates so the cloth does not ripple like a fan.
    public sealed class BannerWave : MonoBehaviour
    {
        public float Amp = 0.16f;
        public float Speed = 2.2f;
        public float Phase;

        Mesh _m;
        Vector3[] _base;
        float _width = 1f;
        float _t;

        void Start()
        {
            var mf = GetComponent<MeshFilter>();
            if (mf == null) { enabled = false; return; }
            _m = mf.mesh;
            _base = _m.vertices;
            _m.MarkDynamic();
            float w = 0f;
            foreach (var v in _base) w = Mathf.Max(w, v.x);
            _width = Mathf.Max(0.01f, w);
        }

        void Update()
        {
            if (_base == null) return;
            _t += Time.deltaTime;
            var v = _m.vertices;
            for (int i = 0; i < v.Length; i++)
            {
                float u = Mathf.Clamp01(Mathf.Abs(_base[i].x) / _width);
                // Pinned at the hoist, free at the fly; the hem trails the head.
                float w = Mathf.Sin(u * 4.6f - _t * Speed + Phase) * Amp * u
                        + Mathf.Sin(u * 2.1f + _t * Speed * 0.6f + Phase) * Amp * 0.4f * u;
                v[i].z = _base[i].z + w;
            }
            _m.vertices = v;
        }
    }
}
