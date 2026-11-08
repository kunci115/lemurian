using System.Collections.Generic;
using UnityEngine;

namespace Lemurian
{
    /// Detailed plants from MeshKit: palms with ringed curved trunks, drooping fronds and coconuts; mangroves with stilt roots;
    /// ferns; tropical shrubs. Each builder places geometry under `parent` at `pos`.
    /// The pieces are built once per shape and shared by every plant of that kind: a palm alone is two dozen
    /// separate meshes, so a grove would otherwise generate — and hold — thousands of identical copies.
    public static class Flora
    {
        static readonly Dictionary<string, Mesh> Shapes = new Dictionary<string, Mesh>();

        static Mesh M(string key, System.Func<Mesh> build)
        {
            if (Shapes.TryGetValue(key, out var mesh)) return mesh;
            mesh = build();
            Shapes[key] = mesh;
            return mesh;
        }

        // Palm bark is ringed and fibrous, not sawn planks: a plain warm-brown material lets the built
        // ring tori read, where the plank texture used to read as lumber at arm's length.
        static Material Trunk() { return Art.Mat(new Color(0.42f, 0.33f, 0.23f), 0f, 0.08f); }
        static Material Leaf(float k) { return Art.Mat(new Color(0.12f + k * 0.08f, 0.36f + k * 0.12f, 0.14f + k * 0.04f), 0f, 0.35f); }

        /// Orientation that points a blade's length (+Y) outward along +Z and bends it downward (its curve axis X -> world down): a drooping frond.
        static readonly Quaternion Droop = Quaternion.LookRotation(Vector3.left, Vector3.forward);

        /// A capsule built to hang down from its origin, laid along `dir` starting at `from`. The shared trunk
        /// segment is modelled one metre long, so `stretch` sets the segment's length on the instance.
        static GameObject Limb(Transform root, Mesh mesh, Material mat, Vector3 from, Vector3 dir, float length, float stretch = 1f)
        {
            var g = Armor.Mk(root, mesh, mat, from + dir * length, Vector3.zero);
            g.transform.localRotation = Quaternion.FromToRotation(Vector3.down, -dir);
            if (stretch != 1f) g.transform.localScale = new Vector3(1f, stretch, 1f);
            return g;
        }

        public static void Palm(Transform parent, Vector3 pos, float height, float yaw, float lean)
        {
            var root = new GameObject("Palm").transform;
            root.SetParent(parent, false);
            root.gameObject.AddComponent<FarCull>();
            root.localPosition = pos;
            root.localEulerAngles = new Vector3(0, yaw, 0);
            var trunk = Trunk();
            var p = Vector3.zero;
            float seg = height / 5f;
            float r = 0.20f;
            float bend = lean * Mathf.Deg2Rad;
            for (int i = 0; i < 5; i++)
            {
                float a = bend * (0.4f + i * 0.35f);
                var dir = new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f);
                float top = r * (1f - i * 0.1f), bottom = r * (1f - (i + 1) * 0.1f);
                var trunkMesh = M("palmSeg" + i, () => MeshKit.TaperedCapsule(top, bottom, 1f, 10, 2));
                Limb(root, trunkMesh, trunk, p, dir, seg * 0.96f, seg * 0.96f);
                var ring = Armor.Mk(root, M("palmRing" + i, () => MeshKit.Torus(bottom * 1.1f, 0.022f, 12, 5)), trunk, p + dir * seg, Vector3.zero);
                ring.transform.localRotation = Quaternion.FromToRotation(Vector3.up, dir);
                p += dir * seg;
            }
            // The fronds hang off a crown joint, not the trunk, so the wind can move the leaves without bending the wood.
            var crown = new GameObject("Crown").transform;
            crown.SetParent(root, false);
            crown.localPosition = p;
            crown.gameObject.AddComponent<Wind>().Amp = 2.2f;
            int fronds = 10;
            for (int f = 0; f < fronds; f++)
            {
                float ang = f * (360f / fronds) + (f % 2) * 8f;
                // Every third frond is a young one, shorter and lifted, so the crown is not one flat skirt.
                bool young = f % 3 == 2;
                var frondMesh = M(young ? "palmFrondYoung" : "palmFrondFull", () => young
                    ? MeshKit.PalmFrond(2.05f, 0.46f, 0.55f, 6)
                    : MeshKit.PalmFrond(2.85f, 0.62f, 0.55f, 9));
                var fr = Armor.Mk(crown, frondMesh,
                    Leaf(f % 3 * 0.3f), Vector3.down * (young ? 0.06f : 0f), Vector3.zero);
                fr.transform.localRotation = Quaternion.Euler(0, ang, 0)
                    * Quaternion.Euler(-((young ? 46f : 14f) + (f % 3) * 9f), 0, 0) * Droop;
            }
            var coconutMesh = M("palmCoconut", () => MeshKit.Lathe(new[] { new Vector2(0.0005f, -0.11f), new Vector2(0.1f, -0.03f), new Vector2(0.1f, 0.05f), new Vector2(0.0005f, 0.11f) }, 10));
            var coconutMat = Art.Mat(new Color(0.28f, 0.2f, 0.1f), 0f, 0.4f);
            for (int c = 0; c < 4; c++)
            {
                float ang = c * 90f * Mathf.Deg2Rad;
                Armor.Mk(root, coconutMesh, coconutMat, p + new Vector3(Mathf.Cos(ang) * 0.18f, -0.22f, Mathf.Sin(ang) * 0.18f), Vector3.zero);
            }
        }

        public static void Mangrove(Transform parent, Vector3 pos, float yaw)
        {
            var root = new GameObject("Mangrove").transform;
            root.SetParent(parent, false);
            root.gameObject.AddComponent<FarCull>();
            root.localPosition = pos;
            root.localEulerAngles = new Vector3(0, yaw, 0);
            var wood = Art.Mat(new Color(0.34f, 0.28f, 0.22f), 0f, 0.06f);
            var stiltMesh = M("mangroveStilt", () => MeshKit.TaperedCapsule(0.05f, 0.028f, 2.3f, 8, 2));
            // Stilt roots splay out from the trunk and dive into the mud.
            for (int i = 0; i < 7; i++)
            {
                float a = i * (360f / 7f) * Mathf.Deg2Rad;
                var dir = new Vector3(Mathf.Cos(a) * 0.55f, -1f, Mathf.Sin(a) * 0.55f).normalized;
                var top = new Vector3(Mathf.Cos(a) * 0.12f, 2.1f, Mathf.Sin(a) * 0.12f);
                var g = Armor.Mk(root, stiltMesh, wood, top, Vector3.zero);
                g.transform.localRotation = Quaternion.FromToRotation(Vector3.down, dir);
            }
            Armor.Mk(root, M("mangroveTrunk", () => MeshKit.TaperedCapsule(0.16f, 0.11f, 1.1f, 10, 2)), wood, new Vector3(0, 2.9f, 0), Vector3.zero);
            // Canopy on its own joint so the crowns rock in the wind while the stilts stay planted.
            var canopy = new GameObject("Canopy").transform;
            canopy.SetParent(root, false);
            canopy.localPosition = new Vector3(0, 3.7f, 0);
            canopy.gameObject.AddComponent<Wind>().Amp = 1.5f;
            for (int c = 0; c < 4; c++)
            {
                float a = c * 90f * Mathf.Deg2Rad + 0.5f;
                var g = Armor.Mk(canopy, M("mangroveCrownSmall", () => MeshKit.Lathe(CrownProfile(1.4f, 0.8f), 14)), Leaf(c * 0.25f), new Vector3(Mathf.Cos(a) * 0.95f, -0.2f + c * 0.08f, Mathf.Sin(a) * 0.95f), Vector3.zero);
                g.transform.localScale = new Vector3(1f, 0.85f, 1f);
            }
            Armor.Mk(canopy, M("mangroveCrownBig", () => MeshKit.Lathe(CrownProfile(1.7f, 1.0f), 16)), Leaf(0.6f), new Vector3(0, 0.2f, 0), Vector3.zero);
        }

        static Vector2[] CrownProfile(float rx, float ry)
        {
            var p = new Vector2[9];
            for (int i = 0; i < 9; i++) { float a = -Mathf.PI * 0.5f + i / 8f * Mathf.PI; p[i] = new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry); }
            return p;
        }

        /// A banana clump: a soft fleshy stem, broad paddle leaves that split at the edges, and a hanging
        /// bunch. Reads instantly as a worked garden beside the hub rather than wild jungle.
        public static void Banana(Transform parent, Vector3 pos, float yaw, float scale)
        {
            var root = new GameObject("Banana").transform;
            root.SetParent(parent, false);
            root.gameObject.AddComponent<FarCull>();
            root.localPosition = pos;
            root.localEulerAngles = new Vector3(0, yaw, 0);
            root.localScale = Vector3.one * scale;
            var stem = Art.Mat(new Color(0.40f, 0.46f, 0.24f), 0f, 0.18f);
            var leaf = Art.Mat(new Color(0.30f, 0.52f, 0.22f), 0f, 0.25f);
            var leaf2 = Art.Mat(new Color(0.38f, 0.58f, 0.24f), 0f, 0.22f);
            float h = 1.75f;
            Armor.Mk(root, M("bananaStem", () => MeshKit.TaperedCapsule(0.11f, 0.20f, 1.75f, 10, 2)), stem, new Vector3(0, h, 0), Vector3.zero);
            var crown = new GameObject("Crown").transform;
            crown.SetParent(root, false);
            crown.localPosition = new Vector3(0, h * 0.94f, 0);
            crown.gameObject.AddComponent<Wind>().Amp = 2.6f;
            int leaves = 7;
            for (int i = 0; i < leaves; i++)
            {
                float a = i / (float)leaves * 360f + (i % 2) * 16f;
                int lenIndex = i % 3, widthIndex = i % 2;
                float len = 1.15f + lenIndex * 0.18f, width = 0.32f + widthIndex * 0.06f;
                var g = Armor.Mk(crown, M("bananaBlade" + lenIndex + "_" + widthIndex,
                        () => MeshKit.CurvedBlade(len, width, 0.62f, 0.42f, lenIndex == 1)),
                    widthIndex == 0 ? leaf : leaf2, Vector3.zero, Vector3.zero);
                // Paddle leaves leave the stem steeply, then arch out and down under their own weight.
                g.transform.localRotation = Quaternion.Euler(0, a, 0) * Quaternion.Euler(-(18f + (i % 4) * 11f), 0, 0) * Droop;
            }
            // A bunch of short green fingers hanging from the stem under the crown.
            var fruit = Art.Mat(new Color(0.66f, 0.66f, 0.26f), 0f, 0.3f);
            for (int b = 0; b < 6; b++)
            {
                float a = b * 24f * Mathf.Deg2Rad;
                Art.Cyl(crown, new Vector3(Mathf.Cos(a) * 0.11f, -0.34f - b * 0.03f, Mathf.Sin(a) * 0.11f),
                    new Vector3(0.055f, 0.20f, 0.055f), fruit);
            }
        }

        public static void Fern(Transform parent, Vector3 pos, float yaw)
        {
            var root = new GameObject("Fern").transform;
            root.SetParent(parent, false);
            root.gameObject.AddComponent<FarCull>();
            root.localPosition = pos;
            root.localEulerAngles = new Vector3(0, yaw, 0);
            var w = root.gameObject.AddComponent<Wind>(); w.Amp = 3.0f; w.Speed = 1.35f;
            var blade = M("fernBlade", () => MeshKit.CurvedBlade(1.1f, 0.18f, 0.35f, 0.6f));
            for (int f = 0; f < 7; f++)
            {
                var fr = Armor.Mk(root, blade, Leaf(0.3f + (f % 2) * 0.3f), Vector3.zero, Vector3.zero);
                fr.transform.localRotation = Quaternion.Euler(0, f * 51f, 0) * Quaternion.Euler(-50f, 0, 0) * Droop;
            }
        }
    }
}
