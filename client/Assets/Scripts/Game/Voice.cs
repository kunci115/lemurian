using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace Lemurian
{
    /// Plays a spoken line and moves the actor's Mouth with the clip's loudness. The server's Speech.voice names a
    /// file under StreamingAssets/Voice; a missing clip, a load error or a silent audio device leaves the mouth on
    /// the text-timed fallback the mouth driver already has, so speech never goes dead because a file is absent.
    public sealed class Voice : MonoBehaviour
    {
        static readonly Dictionary<string, AudioClip> Cache = new Dictionary<string, AudioClip>();

        AudioSource _source;
        Mouth _mouth;
        string _current;
        string _pending;
        float _started;
        float _peak;
        bool _silentChecked;
        float[] _samples;

        /// True when a clip was found (or is already loading); the caller then leaves the mouth to the audio.
        public static bool Play(Mouth mouth, string clip)
        {
            if (mouth == null || string.IsNullOrEmpty(clip)) return false;
            var v = mouth.GetComponent<Voice>();
            if (v == null) v = mouth.gameObject.AddComponent<Voice>();
            return v.Begin(mouth, clip);
        }

        bool Begin(Mouth mouth, string clip)
        {
            if (_current == clip && _source != null && _source.isPlaying) return true;
            _mouth = mouth;
            if (Cache.TryGetValue(clip, out var cached))
            {
                if (cached == null) return false;
                StartClip(cached, clip);
                return true;
            }
            var path = Path.Combine(Application.streamingAssetsPath, "Voice", WithExtension(clip));
            if (!File.Exists(path)) { Cache[clip] = null; return false; }   // absent clip: text timing stays
            _pending = clip;
            StartCoroutine(Load(clip, path));
            return true;
        }

        static string WithExtension(string clip)
        {
            var ext = Path.GetExtension(clip);
            return string.IsNullOrEmpty(ext) ? clip + ".wav" : clip;
        }

        IEnumerator Load(string key, string path)
        {
            using (var req = UnityWebRequestMultimedia.GetAudioClip(new System.Uri(path).AbsoluteUri, TypeOf(path)))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogWarning("Voice clip failed to load: " + path + " (" + req.error + ")");
                    Cache[key] = null;
                    if (_pending == key) _pending = null;
                    yield break;
                }
                var clip = DownloadHandlerAudioClip.GetContent(req);
                Cache[key] = clip;
                if (_pending == key) { _pending = null; StartClip(clip, key); }
            }
        }

        static AudioType TypeOf(string path)
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".ogg": return AudioType.OGGVORBIS;
                case ".mp3": return AudioType.MPEG;
                case ".aiff":
                case ".aif": return AudioType.AIFF;
                default: return AudioType.WAV;
            }
        }

        void StartClip(AudioClip clip, string key)
        {
            if (_source == null)
            {
                _source = gameObject.AddComponent<AudioSource>();
                _source.playOnAwake = false;
                _source.spatialBlend = 1f;      // the line comes from the NPC, not from the player's head
                _source.rolloffMode = AudioRolloffMode.Linear;
                _source.minDistance = 2f;
                _source.maxDistance = 28f;
                _source.volume = 1f;
            }
            _source.Stop();
            _source.clip = clip;
            _source.Play();
            _current = key;
            _started = Time.time;
            _peak = 0f;
            _silentChecked = false;
            if (_mouth != null) _mouth.AudioFallback = false;
        }

        void Update()
        {
            if (_source == null || _mouth == null) return;
            if (!_source.isPlaying)
            {
                if (_current != null)
                {
                    if (System.Environment.GetEnvironmentVariable("LEMURIAN_VOICE") != null)
                        Debug.Log("Voice " + _current + " finished, peak rms " + _peak.ToString("0.000"));
                    _current = null;
                }
                return;
            }
            if (_samples == null || _samples.Length != 256) _samples = new float[256];

            float sum = 0f;
            _source.GetOutputData(_samples, 0);
            for (int i = 0; i < _samples.Length; i++) sum += _samples[i] * _samples[i];
            float rms = Mathf.Sqrt(sum / _samples.Length);
            _peak = Mathf.Max(_peak, rms);

            // Headless runs and machines with no output device report zeros; after a moment of that, fall back to a
            // syllable rhythm so the face still moves while the clip plays (looks right when only a video is taken).
            float level = rms;
            if (!_silentChecked && Time.time - _started > 1f)
            {
                _silentChecked = true;
                if (_peak < 0.002f) _mouth.AudioFallback = true;
                if (System.Environment.GetEnvironmentVariable("LEMURIAN_VOICE") != null)
                    Debug.Log("Voice " + _current + " at 1s: peak rms " + _peak.ToString("0.000") +
                              (_mouth.AudioFallback ? " (silent device, rhythm fallback)" : " (audio driven)"));
            }
            if (_mouth.AudioFallback)
            {
                float t = Time.time - _started;
                level = Mathf.Abs(Mathf.Sin(t * 9.5f)) * (0.55f + 0.45f * Mathf.Abs(Mathf.Sin(t * 2.7f))) * 0.75f;
            }
            _mouth.SpeakLevel(Mathf.Clamp01(level * 3.2f));
        }

        void OnDisable()
        {
            if (_mouth != null) _mouth.AudioFallback = false;
        }
    }
}
