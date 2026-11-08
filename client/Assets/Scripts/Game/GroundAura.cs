using UnityEngine;

namespace Lemurian
{
    /// A turning rune ring under the feet while a weapon is drawn (hidden in the relaxed stance); stronger for higher gear sets.
    public static class GroundAura
    {
        public static void Add(Transform root, bool atlantean, int tier)
        {
            var g = new GameObject("GroundAura").transform; g.SetParent(root, false); g.localPosition = new Vector3(0, 0.03f, 0);
            g.gameObject.AddComponent<StanceItem>();
            var col = atlantean ? new Color(0.3f, 0.95f, 1f) : new Color(1f, 0.55f, 0.18f);
            float a = tier <= 0 ? 0.16f : tier == 1 ? 0.28f : 0.42f;
            var m = Art.Ghost(new Color(col.r, col.g, col.b, a));
            var m2 = Art.Ghost(new Color(1f, 1f, 1f, a * 0.55f));
            var outer = new GameObject("Outer").transform; outer.SetParent(g, false); outer.gameObject.AddComponent<Ambient>().Spin = 24f;
            var inner = new GameObject("Inner").transform; inner.SetParent(g, false); inner.gameObject.AddComponent<Ambient>().Spin = -38f;
            Armor.Mk(outer, Annulus(0.86f, 0.9f), m, Vector3.zero);
            Armor.Mk(inner, Annulus(0.58f, 0.6f), m2, Vector3.zero);
            for (int i = 0; i < 12; i++)
            {
                float ang = i * 30f;
                Armor.Mk(outer, MeshKit.RoundedBox(new Vector3(0.05f, 0.002f, 0.14f), 0.001f, 1, 1f), m, Quaternion.Euler(0, ang, 0) * new Vector3(0, 0, 0.98f), new Vector3(0, ang, 0));
            }
            if (tier >= 1)
                for (int i = 0; i < 6; i++)
                {
                    float ang = i * 60f;
                    Armor.Mk(inner, MeshKit.RoundedBox(new Vector3(0.04f, 0.002f, 0.2f), 0.001f, 1, 1f), m2, Quaternion.Euler(0, ang + 30f, 0) * new Vector3(0, 0, 0.42f), new Vector3(0, ang + 30f, 0));
                }
        }

        static Mesh Annulus(float r0, float r1) { return MeshKit.Lathe(new[] { new Vector2(r0, 0f), new Vector2(r1, 0f) }, 48, 1f, "Annulus"); }
    }
}
