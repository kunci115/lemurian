using System.Collections.Generic;
using UnityEngine;

namespace Lemurian
{
    /// A short history of the positions the server sent for one entity, sampled a fixed delay in the past so the
    /// body moves along the line between two known points instead of chasing the newest one. Twenty snapshots a
    /// second are enough when the renderer reads 2.5 ticks (125 ms) behind: every frame then falls between two
    /// packets, and the velocity it reports is the server's own walking speed rather than a frame-to-frame delta.
    ///
    /// Pure math, no Unity scene objects, so the timing behaviour is testable without a play session.
    public sealed class SnapshotTrack
    {
        struct Snap
        {
            public float T;
            public Vector3 P;
        }

        /// Offered to the renderer as "now minus this". Two and a half ticks at the server's 20 Hz hides one lost
        /// packet without adding so much lag that the body reads as dragging behind its own footsteps.
        public const float RenderDelay = 0.125f;

        /// A single jump this large in one packet is a teleport (portal, respawn), not a step, so the history is
        /// dropped rather than interpolated across.
        const float MaxStep = 3f;

        const int Capacity = 16;

        readonly List<Snap> _s = new List<Snap>(Capacity);

        public int Count { get { return _s.Count; } }

        public void Clear() { _s.Clear(); }

        /// Records a server position stamped with the local clock time it arrived. Repeated packets for the same
        /// frame replace the last entry, and a teleport resets the history.
        public void Add(float t, Vector3 p)
        {
            int n = _s.Count;
            if (n > 0)
            {
                var last = _s[n - 1];
                if ((p - last.P).sqrMagnitude > MaxStep * MaxStep) { _s.Clear(); n = 0; }
                else if (last.T >= t) { _s[n - 1] = new Snap { T = t, P = p }; return; }
            }
            _s.Add(new Snap { T = t, P = p });
            if (_s.Count > Capacity) _s.RemoveAt(0);
        }

        /// Position and velocity at `renderT`. Returns false when there is not enough history to interpolate (one
        /// point, or none), and fills `p` with the best known position anyway; the caller may fall back to easing
        /// toward its own target. Between the newest two points the sample is linear, and past the newest it
        /// extrapolates for at most `maxExtrapolate` seconds so a dropped packet is a short glide, not a stall.
        public bool Sample(float renderT, float maxExtrapolate, out Vector3 p, out Vector3 v)
        {
            int n = _s.Count;
            v = Vector3.zero;
            if (n == 0) { p = Vector3.zero; return false; }
            if (n == 1) { p = _s[0].P; return false; }

            if (renderT <= _s[0].T)
            {
                // Before the oldest point there is nothing to interpolate against; hold still at the first sample.
                p = _s[0].P;
                v = Velocity(_s[0], _s[1]);
                return true;
            }

            for (int i = 1; i < n; i++)
            {
                if (renderT > _s[i].T) continue;
                var a = _s[i - 1];
                var b = _s[i];
                float span = b.T - a.T;
                float u = span > 1e-4f ? Mathf.Clamp01((renderT - a.T) / span) : 1f;
                p = Vector3.Lerp(a.P, b.P, u);
                v = span > 1e-4f ? (b.P - a.P) / span : Vector3.zero;
                return true;
            }

            var prev = _s[n - 2];
            var last = _s[n - 1];
            float dt = last.T - prev.T;
            if (dt <= 1e-4f) { p = last.P; return true; }
            v = (last.P - prev.P) / dt;
            float ahead = renderT - last.T;
            p = last.P + v * Mathf.Min(ahead, Mathf.Max(0f, maxExtrapolate));
            // With the cap spent there is nothing left to learn from: hold the pose and stop the walk cycle
            // rather than report a velocity the body is no longer allowed to use.
            if (ahead >= maxExtrapolate) v = Vector3.zero;
            return true;
        }

        static Vector3 Velocity(Snap a, Snap b)
        {
            float span = b.T - a.T;
            return span > 1e-4f ? (b.P - a.P) / span : Vector3.zero;
        }
    }
}
