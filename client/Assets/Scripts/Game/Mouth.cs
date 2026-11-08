using UnityEngine;

namespace Lemurian
{
    /// A talking mouth. The NPC speech layer only needs Say() with the line and how long the voice runs;
    /// the VRM body maps that onto its facial blend shapes, the procedural head onto a hinged jaw.
    /// Real TTS can drive it instead: call SpeakLevel() each frame with the audio RMS while the clip plays.
    public abstract class Mouth : MonoBehaviour
    {
        public bool Speaking { get { return _t > 0f; } }
        /// 0..1, fed by the voice clip. A negative value means "use the written line's own rhythm".
        public float AudioLevel = -1f;
        /// Set by Voice when the clip plays but the device reports no signal (headless, muted): use a rhythm instead.
        public bool AudioFallback;

        protected string Line = "";
        protected float Duration = 1f;
        protected float Elapsed;
        float _t;

        public void Say(string text, float seconds)
        {
            Line = text ?? "";
            Duration = Mathf.Max(0.2f, seconds);
            Elapsed = 0f;
            _t = Duration;
            AudioLevel = -1f;
            OnSay();
        }

        public void StopTalk() { _t = 0f; Elapsed = 0f; }
        public void SpeakLevel(float level) { AudioLevel = Mathf.Clamp01(level); _t = Mathf.Max(_t, 0.05f); }

        protected void Tick(float dt)
        {
            if (_t > 0f) { _t -= dt; Elapsed += dt; if (_t <= 0f) { AudioLevel = -1f; OnEnd(); } }
            else if (AudioLevel >= 0f) { /* a clip can start before Say(); keep it alive */ }
        }

        protected virtual void OnSay() { }
        protected virtual void OnEnd() { }

        /// The mouth and its owner are both in this object's children: helper for the speech network layer.
        public static Mouth Of(GameObject actor) { return actor != null ? actor.GetComponentInChildren<Mouth>(true) : null; }
    }
}
