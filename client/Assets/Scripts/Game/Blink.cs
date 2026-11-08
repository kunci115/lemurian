using System.Collections.Generic;
using UnityEngine;

namespace Lemurian
{
    /// Closes the eyes every few seconds. An unblinking face reads as a mask however good the eyes are, and
    /// since every face here is primitives, a blink is the cheapest life there is: the eye parts are squashed
    /// on the axis that runs down the face, which turns a ball into a line for a tenth of a second.
    public sealed class Blink : MonoBehaviour
    {
        struct Part
        {
            public Transform T;
            public Vector3 S;
            public int Axis;      // the local axis that points up the face; that is the one a lid squeezes
        }

        const float Closed = 0.06f;   // fraction of the eye's height left at the middle of a blink
        const float Duration = 0.13f;

        Part[] _parts;
        float _t, _next, _seed;
        bool _forced;                 // dev: The environment switch keeps the eyes shut for a screenshot

        void Start()
        {
            _forced = System.Environment.GetEnvironmentVariable("LEMURIAN_BLINK") == "1";
            _seed = Mathf.Abs(transform.position.x * 3.1f + transform.position.z * 1.7f) % 3.7f;
            var found = new List<Part>();
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name == "EyeW" || t.name == "Iris" || t.name == "Pupil" || t.name == "Catch")
                {
                    // Eyes are lathed along their own Y and then turned 90 degrees, so "up" is not the same
                    // local axis for the eye as for the catchlight ball; ask each one where world up is.
                    var up = t.InverseTransformDirection(Vector3.up);
                    int axis = Mathf.Abs(up.y) >= Mathf.Abs(up.x) && Mathf.Abs(up.y) >= Mathf.Abs(up.z) ? 1 : (Mathf.Abs(up.x) >= Mathf.Abs(up.z) ? 0 : 2);
                    found.Add(new Part { T = t, S = t.localScale, Axis = axis });
                }
            _parts = found.ToArray();
            _next = 1.1f + _seed;
        }

        void Update()
        {
            if (_parts.Length == 0) return;
            _t += Time.deltaTime;
            if (_forced)
            {
                Apply(1f);
                return;
            }
            if (_t < _next) return;
            float k = (_t - _next) / Duration;
            if (k >= 1f)
            {
                Apply(0f);
                // A quiet hash of the seed and the time, so a crowd does not blink in unison and no two
                // blinks land on the same rhythm.
                _next = _t + 2.0f + Mathf.Repeat(Mathf.Sin(_seed * 12.9898f + _t * 4.1414f) * 43758.5453f, 3.5f);
                return;
            }
            // Shut fast, open slowly: the eyelid drops in a third of the blink and lifts over the rest.
            float shut = k < 0.34f ? k / 0.34f : 1f - (k - 0.34f) / 0.66f;
            Apply(shut);
        }

        /// 0 = open, 1 = shut. Only the vertical axis is squeezed, so the eye narrows rather than shrinking.
        void Apply(float shut)
        {
            float f = Mathf.Lerp(1f, Closed, shut);
            for (int i = 0; i < _parts.Length; i++)
            {
                var p = _parts[i];
                if (p.T == null) continue;
                var s = p.S;
                s[p.Axis] *= f;
                p.T.localScale = s;
            }
        }
    }
}
