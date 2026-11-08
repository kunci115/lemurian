using UnityEngine;

namespace Lemurian
{
    /// A portal gate: a glowing rune ring on the ground, two stone posts with a lintel, a soft light column and drifting motes.
    /// Walking into the ring for one second takes you through (the server decides; this only draws it).
    public static class PortalGate
    {
        public static void Build(Transform parent, float x, float z, float radius, bool ash)
        {
            var root = new GameObject("PortalGate").transform;
            root.SetParent(parent, false);
            root.position = new Vector3(x, Ground.Y(x, z), z);
            var col = ash ? new Color(1f, 0.55f, 0.18f) : new Color(0.3f, 0.92f, 1f);
            var glow = Art.Mat(col, 2.2f, 0.7f);
            var stone = Art.Textured("rock_wall_08", ash ? new Color(0.75f, 0.62f, 0.58f) : new Color(0.85f, 0.9f, 0.95f));
            var rune = Art.Mat(col, 1.6f, 0.8f);
            // ground rings
            var ring = Armor.Mk(root, MeshKit.Torus(radius, 0.06f, 48, 6), glow, new Vector3(0, 0.08f, 0));
            ring.AddComponent<Ambient>().PulseAmp = 0.03f;
            var inner = new GameObject("Runes").transform; inner.SetParent(root, false); inner.gameObject.AddComponent<Ambient>().Spin = 40f;
            Armor.Mk(inner, MeshKit.Torus(radius * 0.7f, 0.035f, 40, 5), rune, new Vector3(0, 0.1f, 0));
            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f * Mathf.Deg2Rad;
                Armor.Mk(inner, MeshKit.RoundedBox(new Vector3(0.1f, 0.02f, 0.34f), 0.01f, 1, 1f), rune, new Vector3(Mathf.Cos(a) * radius * 0.85f, 0.1f, Mathf.Sin(a) * radius * 0.85f), new Vector3(0, -i * 45f, 0));
            }
            // a pale disc and a light column: the column is stacked bands that fade with height,
            // so its edge is a glow rather than the hard outline of a glass cone.
            Armor.Mk(root, MeshKit.Lathe(new[] { new Vector2(0.001f, 0f), new Vector2(radius * 0.95f, 0f) }, 36, 1f, "Disc"), Art.Ghost(new Color(col.r, col.g, col.b, 0.22f)), new Vector3(0, 0.07f, 0));
            for (int k = 0; k < 6; k++)
            {
                float t0 = k / 6f;
                float r0 = Mathf.Lerp(radius * 0.92f, radius * 0.30f, t0);
                float r1 = Mathf.Lerp(radius * 0.92f, radius * 0.30f, (k + 1) / 6f);
                Armor.Mk(root, MeshKit.Lathe(new[] { new Vector2(r0, 0f), new Vector2(r1, 1.02f) }, 24, 1f, "ColumnBand"),
                    Art.Ghost(new Color(col.r, col.g, col.b, Mathf.Lerp(0.12f, 0.014f, t0))), new Vector3(0, 0.1f + k * 1f, 0));
            }
            // arch: two posts and a lintel behind the ring
            for (int s = -1; s <= 1; s += 2)
                Ruins.Pillar(root, new Vector3(s * (radius + 0.7f), 0f, 0f), false, 7 + s, stone, rune, 0.5f);
            Ruins.Lintel(root, new Vector3(-(radius + 0.7f), 3.7f, 0f), new Vector3(radius + 0.7f, 3.7f, 0f), stone, rune);
            Armor.Mk(root, MeshKit.Torus(1.1f, 0.05f, 28, 5), glow, new Vector3(0, 3.6f, 0), new Vector3(90, 0, 0));
            Art.PointLight(root, new Vector3(0, 2.2f, 0), col, 14f, 1.6f);
            var rng = new System.Random((int)(x * 31 + z * 17));
            for (int i = 0; i < 12; i++)
            {
                var m = Art.Ball(root, new Vector3((float)(rng.NextDouble() * 2 - 1) * radius * 0.8f, 0.5f + (float)rng.NextDouble() * 3.5f, (float)(rng.NextDouble() * 2 - 1) * radius * 0.8f), Vector3.one * 0.07f, glow);
                var am = m.AddComponent<Ambient>(); am.BobAmp = 0.3f; am.BobSpeed = 0.6f + (float)rng.NextDouble();
            }
        }
    }
}
