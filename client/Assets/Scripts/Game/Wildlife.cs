using UnityEngine;

namespace Lemurian
{
    /// Life in the air: gulls wheeling over the coast and the hub. Each bird is a small procedural build
    /// (body, tail, two wings on pivots) flown by BirdFlight, which orbits a centre, flaps and banks.
    public static class Wildlife
    {
        public static void Birds(Transform parent, Vector3 centre, float radius, float height, int count, int seed)
        {
            var white = Art.Mat(new Color(0.93f, 0.93f, 0.90f), 0f, 0.2f);
            var grey = Art.Mat(new Color(0.66f, 0.68f, 0.70f), 0f, 0.25f);
            var tip = Art.Mat(new Color(0.16f, 0.16f, 0.17f), 0f, 0.3f);
            var bodyMesh = MeshKit.TaperedCapsule(0.05f, 0.018f, 0.20f, 8, 2);
            var wingMesh = MeshKit.CurvedBlade(0.55f, 0.12f, 0.18f, 0.4f);
            var rng = new System.Random(seed);
            for (int i = 0; i < count; i++)
            {
                var root = new GameObject("Gull").transform;
                root.SetParent(parent, false);
                // Capsule hangs from y=0; laid down it runs back from the chest, with a small head ball forward.
                var body = Armor.Mk(root, bodyMesh, white, new Vector3(0f, 0f, 0.04f));
                body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                Art.Ball(root, new Vector3(0f, 0.012f, 0.15f), Vector3.one * 0.062f, white);
                var tail = Armor.Mk(root, MeshKit.CurvedBlade(0.14f, 0.06f, -0.1f, 0.3f), grey, new Vector3(0f, 0.005f, -0.16f));
                tail.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                Transform[] pivots = new Transform[2];
                for (int s = 0; s < 2; s++)
                {
                    int sign = s == 0 ? -1 : 1;
                    var pivot = new GameObject("Wing").transform;
                    pivot.SetParent(root, false);
                    pivot.localPosition = new Vector3(sign * 0.035f, 0.012f, 0.01f);
                    var w = Armor.Mk(pivot, wingMesh, white, Vector3.zero);
                    // The blade grows along +Y: lay it along the body's X for a wing, grey toward the tip.
                    w.transform.localRotation = Quaternion.Euler(0f, 0f, -sign * 90f);
                    Armor.Mk(w.transform, MeshKit.CurvedBlade(0.16f, 0.09f, 0.1f, 0.3f), tip, new Vector3(0f, 0.44f, 0f));
                    pivots[s] = pivot;
                }
                var fly = root.gameObject.AddComponent<BirdFlight>();
                fly.Centre = centre;
                fly.Radius = radius * (0.55f + (float)rng.NextDouble() * 0.9f);
                fly.Height = height + (float)rng.NextDouble() * 10f;
                fly.Angle = (float)rng.NextDouble() * 360f;
                fly.Speed = 9f + (float)rng.NextDouble() * 6f;
                fly.Phase = (float)rng.NextDouble() * 6.28f;
                fly.WingL = pivots[0];
                fly.WingR = pivots[1];
            }
        }
    }

    /// Circles a gull around a centre: tangent heading, a slow bank into the turn, a wing flap that settles
    /// into a glide, and a height bob so a flock does not fly on a rail.
    public sealed class BirdFlight : MonoBehaviour
    {
        public Vector3 Centre;
        public float Radius = 40f, Height = 28f, Angle, Speed = 11f, Phase;
        public Transform WingL, WingR;

        float _t;

        void Update()
        {
            _t += Time.deltaTime;
            float a = (Angle + _t * Speed / Mathf.Max(8f, Radius)) * Mathf.Deg2Rad;
            var p = Centre + new Vector3(Mathf.Cos(a) * Radius, 0f, Mathf.Sin(a) * Radius);
            p.y = Centre.y + Height + Mathf.Sin(_t * 0.31f + Phase) * 2.2f;
            transform.position = p;
            // Head along the tangent, banked into the orbit.
            var tangent = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a));
            transform.rotation = Quaternion.LookRotation(tangent, Vector3.up) * Quaternion.Euler(8f, 0f, 22f);
            // Flap in bursts (glide between), and never the two wings out of phase.
            float flap = Mathf.Sin(_t * 7.5f + Phase) * (0.55f + 0.45f * Mathf.Sin(_t * 0.7f + Phase));
            if (WingL != null) WingL.localRotation = Quaternion.Euler(0f, 0f, -flap * 34f - 6f);
            if (WingR != null) WingR.localRotation = Quaternion.Euler(0f, 0f, flap * 34f + 6f);
        }
    }
}
