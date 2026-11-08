using UnityEngine;

namespace Lemurian
{
    /// Stylized fire for lanterns, braziers and hearths: three lathed teardrop lobes leaning against each other.
    /// A silhouette reads at ten metres; no particles, so a fire costs three meshes.
    public static class Fire
    {
        static Mesh _lobe;

        static Mesh Lobe()
        {
            if (_lobe == null)
                _lobe = MeshKit.Lathe(new[]
                {
                    new Vector2(0.001f, 0f), new Vector2(0.22f, 0.04f), new Vector2(0.38f, 0.18f),
                    new Vector2(0.42f, 0.34f), new Vector2(0.34f, 0.55f), new Vector2(0.20f, 0.76f),
                    new Vector2(0.07f, 0.92f), new Vector2(0.001f, 1f),
                }, 7, 1f, "FlameLobe");
            return _lobe;
        }

        /// height is the tallest tongue in metres; the root sits where the fire starts.
        public static GameObject Build(Transform parent, Vector3 pos, float height, Material m, float yaw = 0f)
        {
            var root = new GameObject("Fire");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = pos;
            root.transform.localEulerAngles = new Vector3(0, yaw, 0);
            Tongue(root.transform, m, Vector3.zero, height, 0.78f, 0f);
            Tongue(root.transform, m, new Vector3(-height * 0.30f, 0f, 0f), height * 0.60f, 0.52f, 26f);
            Tongue(root.transform, m, new Vector3(height * 0.26f, 0f, height * 0.08f), height * 0.48f, 0.46f, -29f);
            return root;
        }

        static void Tongue(Transform parent, Material m, Vector3 pos, float height, float width, float lean)
        {
            var g = Armor.Mk(parent, Lobe(), m, pos);
            g.transform.localScale = new Vector3(height * width, height, height * width);
            g.transform.localEulerAngles = new Vector3(0, Random.Range(0f, 360f), lean);
        }
    }
}
