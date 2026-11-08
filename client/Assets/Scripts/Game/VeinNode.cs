using UnityEngine;
using Lemurian.Net;

namespace Lemurian
{
    /// A listening node: a fractured outcrop of the Auric Vein, grown from primitives like the rest of the world.
    /// The server owns the node, its cooldown and the grain; this only gives the place a silhouette and a pulse so
    /// players can see where to hold the ten-breath channel. Each node's shards are laid out from its id, so the
    /// same node looks the same on every visit and two nodes side by side do not read as copies.
    public static class VeinNode
    {
        static readonly Color Rock = new Color(0.23f, 0.22f, 0.24f);
        static readonly Color Deep = new Color(0.16f, 0.20f, 0.23f);
        static readonly Color Glow = new Color(0.34f, 0.92f, 0.86f);

        public static Transform Build(Transform parent, NodeInfo n)
        {
            var root = new GameObject("VeinNode_" + n.Id + "_" + n.Name).transform;
            root.SetParent(parent, false);
            float y = Ground.Y(n.X, n.Y);
            root.localPosition = new Vector3(n.X, y, n.Y);

            var rng = new System.Random(unchecked((int)n.Id * 7919 + 17));
            float R(float a, float b) { return a + (float)rng.NextDouble() * (b - a); }

            // Broken basalt collar, half sunk, so the crystals look torn out of the ground rather than dropped on it.
            var stone = Art.Mat(Rock, 0f, 0.12f);
            for (int i = 0; i < 7; i++)
            {
                float a = i / 7f * Mathf.PI * 2f + R(-0.22f, 0.22f);
                float r = R(1.15f, 1.85f);
                var b = Art.Ball(root, new Vector3(Mathf.Cos(a) * r, R(-0.16f, 0.02f), Mathf.Sin(a) * r),
                    new Vector3(R(0.55f, 1.05f), R(0.28f, 0.52f), R(0.55f, 1.05f)), i % 3 == 0 ? stone : Art.Mat(Deep, 0f, 0.1f));
                b.transform.localEulerAngles = new Vector3(R(-18f, 18f), R(0f, 360f), R(-18f, 18f));
            }

            // The seam: a ring of quiet light where the Vein shows through the ground, and the shards it feeds.
            var ring = Art.Cyl(root, new Vector3(0f, 0.025f, 0f), new Vector3(2.15f, 0.012f, 2.15f), Art.Ghost(new Color(Glow.r, Glow.g, Glow.b, 0.16f)));
            Art.Prim(PrimitiveType.Cylinder, ring.transform, new Vector3(0f, 1f, 0f), new Vector3(0.8f, 1f, 0.8f), Art.Ghost(new Color(Glow.r, Glow.g, Glow.b, 0.10f)));

            var shards = new GameObject("Shards").transform;
            shards.SetParent(root, false);
            int count = rng.Next(7, 12);
            for (int i = 0; i < count; i++)
            {
                float a = i / (float)count * Mathf.PI * 2f + R(-0.35f, 0.35f);
                float r = R(0.10f, 0.85f);
                float h = R(0.65f, 1.85f) * (r < 0.35f ? 1.25f : 1f); // the middle shards stand tallest
                float w = R(0.14f, 0.30f);
                bool hot = i % 4 == 0;
                var m = Art.Mat(hot ? Color.Lerp(Glow, Art.Violet, 0.35f) : Color.Lerp(Glow, new Color(0.16f, 0.55f, 0.62f), 0.45f),
                    hot ? 1.5f : 0.9f, 0.55f);
                var g = Art.Pyramid(shards, new Vector3(Mathf.Cos(a) * r, 0.02f, Mathf.Sin(a) * r), w, w, h, m, R(0f, 90f));
                g.transform.localEulerAngles = new Vector3(R(-26f, 26f) * Mathf.Sin(a), R(0f, 360f), R(-26f, 26f) * Mathf.Cos(a));
                var amb = g.AddComponent<Ambient>();
                amb.Phase = R(0f, 6.28f);
                amb.PulseAmp = 0.015f;
            }

            // A few motes circling the crown: the Vein's memory of sound, the thing the channel listens to.
            var motes = new GameObject("Motes").transform;
            motes.SetParent(root, false);
            motes.localPosition = new Vector3(0f, 1.55f, 0f);
            for (int i = 0; i < 4; i++)
            {
                float a = i / 4f * Mathf.PI * 2f;
                Art.Ball(motes, new Vector3(Mathf.Cos(a) * 0.95f, R(-0.15f, 0.25f), Mathf.Sin(a) * 0.95f),
                    Vector3.one * 0.075f, Art.Mat(Glow, 2.2f, 0.8f));
            }
            var whirl = motes.gameObject.AddComponent<Ambient>();
            whirl.Spin = 11f;
            whirl.BobAmp = 0.05f;
            whirl.BobSpeed = 0.9f;

            var light = Art.PointLight(root, new Vector3(0f, 1.25f, 0f), Glow, 6.5f, 1.05f);
            var pulse = shards.gameObject.AddComponent<Ambient>();
            pulse.Glow = light; pulse.GlowBase = 1.05f; pulse.GlowAmp = 0.22f;
            return root;
        }

        /// Builds (or rebuilds) every node in the zone under `zoneRoot`. Called when the server sends the node list.
        public static void BuildAll(Transform zoneRoot, System.Collections.Generic.List<NodeInfo> nodes, ref Transform built)
        {
            if (built != null) Object.Destroy(built.gameObject);
            var root = new GameObject("ListeningNodes").transform;
            root.SetParent(zoneRoot, false);
            built = root;
            if (nodes == null) return;
            foreach (var n in nodes)
            {
                // Ash Peak draws the Cold Hearth as a stone bowl with a banked ember; a crystal cluster there
                // would fight its own art. Every other listening node is a tear in the Vein.
                if (n.Name == "Cold Hearth") continue;
                Build(root, n);
            }
        }
    }
}
