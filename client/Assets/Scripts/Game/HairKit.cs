using UnityEngine;

namespace Lemurian
{
    /// Short procedural hairstyles for VRM bodies (owner: long hair makes head armor hard to fit). Style 0 keeps the model's own hair;
    /// 1 cropped, 2 spiky, 3 topknot (sanggul), 4 crest, 5 swept, 6 shaved. With a helmet worn the hair is not drawn at all.
    public static class HairKit
    {
        static Mesh Dome(float r, float h) { return MeshKit.Dome(r, h, 18, 7); }
        static GameObject Tuft(Transform p, Material m, Vector3 pos, float len, float r0, Vector3 dir)
        {
            var g = Armor.Mk(p, MeshKit.TaperedCapsule(r0, r0 * 0.12f, len, 7, 1), m, pos);
            g.transform.localRotation = Quaternion.FromToRotation(Vector3.down, dir.normalized);
            return g;
        }

        public static void Apply(Transform modelRoot, Transform head, byte[] app, bool helm, VrmTint tint)
        {
            app = Appearance.Normalise(app);
            int style = app[Appearance.HairStyle];
            if (style <= 0) return;
            // hide the model's own hair meshes
            foreach (var r in modelRoot.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials; bool all = mats.Length > 0, any = false;
                foreach (var m in mats) { if (m == null || !m.name.Contains("_HAIR")) all = false; else any = true; }
                if (all) r.enabled = false;
                else if (any)
                {
                    // back-hair is a submesh of the body mesh: swap its slot for an invisible material
                    for (int i = 0; i < mats.Length; i++) if (mats[i] != null && mats[i].name.Contains("_HAIR")) mats[i] = Art.Ghost(new Color(0f, 0f, 0f, 0f));
                    r.sharedMaterials = mats;
                }
            }
            if (helm) return;
            Color col = app[Appearance.Hair] > 0 ? Appearance.HairColors[app[Appearance.Hair] - 1] : new Color(0.08f, 0.08f, 0.1f);
            var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            var mat = new Material(sh); mat.SetColor("_BaseColor", col); mat.color = col;
            var dark = new Material(sh); var dc = col * 0.62f; dc.a = 1f; dark.SetColor("_BaseColor", dc); dark.color = dc;
            if (tint != null) { tint.Mats.Add(mat); tint.Base.Add(col); tint.Mats.Add(dark); tint.Base.Add(dc); }
            var hair = new GameObject("Hair").transform; hair.SetParent(head, false);
            // The cap used to sit at -0.032 and reach 0.14 forward, so its rim overhung the brow like a visor and
            // covered the eyes on every character. It now sits a little higher and pulled back to the hairline;
            // the fringe tufts (shortened below) finish the front edge without hanging over the eyes.
            Armor.Mk(hair, Dome(style == 6 ? 0.112f : 0.118f, style == 6 ? 0.105f : 0.118f), style == 6 ? dark : mat, new Vector3(0, -0.020f, -0.012f));
            switch (style)
            {
                case 1: // cropped with a short fringe
                    // The fringe is a row of short tufts along the hairline, angled down and outward: long ones
                    // hung over the eyes, and none at all left the cap reading as a swim cap.
                    for (int i = -3; i <= 3; i++) Tuft(hair, mat, new Vector3(i * 0.032f, 0.026f, 0.104f - Mathf.Abs(i) * 0.014f), 0.032f, 0.024f, new Vector3(i * 0.25f, -1f, 0.45f));
                    break;
                case 2: // spiky
                    for (int i = 0; i < 10; i++)
                    {
                        float a = i / 10f * Mathf.PI * 2f; float rr = 0.085f;
                        Tuft(hair, mat, new Vector3(Mathf.Cos(a) * rr, 0.1f, Mathf.Sin(a) * rr), 0.14f, 0.034f, new Vector3(-Mathf.Cos(a) * 0.9f, -0.5f, -Mathf.Sin(a) * 0.9f) * -1f);
                    }
                    for (int i = -2; i <= 2; i++) Tuft(hair, dark, new Vector3(i * 0.04f, 0.1f, 0.098f), 0.07f, 0.026f, new Vector3(i * 0.3f, -1f, 0.35f));
                    break;
                case 3: // topknot
                    Armor.Mk(hair, MeshKit.Lathe(new[] { new Vector2(0.001f, -0.05f), new Vector2(0.05f, -0.03f), new Vector2(0.06f, 0.01f), new Vector2(0.04f, 0.05f), new Vector2(0.001f, 0.06f) }, 14, 1f, "Knot"), mat, new Vector3(0, 0.17f, -0.045f));
                    Armor.Mk(hair, MeshKit.Torus(0.05f, 0.008f, 16, 5), dark, new Vector3(0, 0.13f, -0.045f));
                    for (int i = -2; i <= 2; i++) Tuft(hair, mat, new Vector3(i * 0.04f, 0.098f, 0.1f), 0.05f, 0.022f, new Vector3(i * 0.15f, -1f, 0.4f));
                    break;
                case 4: // crest: a ridge of upright tufts front to back
                    for (int i = 0; i < 7; i++)
                    {
                        float t = i / 6f; float z = Mathf.Lerp(0.07f, -0.09f, t);
                        var tf = Tuft(hair, mat, new Vector3(0, Mathf.Lerp(0.1f, 0.08f, t), z), 0.1f + 0.08f * Mathf.Sin(t * Mathf.PI), 0.036f, new Vector3(0, 1f, -0.25f - t * 0.5f));
                        tf.transform.localScale = new Vector3(0.7f, 1f, 1f);
                    }
                    break;
                case 5: // swept to one side
                    for (int i = -3; i <= 3; i++) Tuft(hair, mat, new Vector3(i * 0.036f, 0.105f, 0.094f), 0.1f, 0.028f, new Vector3(0.55f + i * 0.08f, -1f, 0.35f));
                    Tuft(hair, dark, new Vector3(-0.08f, 0.06f, 0.07f), 0.07f, 0.026f, new Vector3(-0.2f, -1f, 0.3f));
                    break;
            }
        }
    }
}
