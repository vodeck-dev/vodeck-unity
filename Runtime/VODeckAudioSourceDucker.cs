using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace VODeck.Runtime
{
    /// <summary>
    /// 60 Hz SmoothStep S-curve audio ducker for Unity AudioSources and AudioMixer exposed parameters.
    /// Ducks Music to 0.68x linear and Ambience to 0.84x linear while dialogue plays,
    /// capturing baselines once before ducking so overlapping PlayLine() calls never clobber levels.
    /// </summary>
    public sealed class VODeckAudioSourceDucker : MonoBehaviour
    {
        [Header("Ducking Targets")]
        [Range(0.05f, 1.0f)]
        [SerializeField] private float musicDuckGain = 0.68f;

        [Range(0.05f, 1.0f)]
        [SerializeField] private float ambienceDuckGain = 0.84f;

        [Header("SmoothStep Timing (Unscaled Seconds)")]
        [Min(0.01f)]
        [SerializeField] private float fadeInDuration = 0.14f;

        [Min(0.01f)]
        [SerializeField] private float releaseDuration = 0.28f;

        [Range(30f, 120f)]
        [SerializeField] private float updateRateHz = 60f;

        [Header("Direct AudioSource Targets (Optional)")]
        [SerializeField] private List<AudioSource> musicSources = new List<AudioSource>();
        [SerializeField] private List<AudioSource> ambienceSources = new List<AudioSource>();

        [Header("AudioMixer Exposed Parameters (Optional)")]
        [SerializeField] private AudioMixer audioMixer;
        [SerializeField] private string musicMixerParam = "MusicVolume";
        [SerializeField] private string ambienceMixerParam = "AmbienceVolume";

        private readonly Dictionary<AudioSource, float> _musicBaseVolumes = new Dictionary<AudioSource, float>();
        private readonly Dictionary<AudioSource, float> _ambienceBaseVolumes = new Dictionary<AudioSource, float>();

        private bool _baselinesCaptured;
        private bool _hasMusicMixerBase;
        private float _musicBaseMixerDb;
        private bool _hasAmbienceMixerBase;
        private float _ambienceBaseMixerDb;

        private bool _targetDucked;
        private float _blend; // 0 = unducked (1.0x), 1 = fully ducked
        private float _tickAccumulator;

        public bool IsDucked => _targetDucked || _blend > 0.0001f;
        public float CurrentMusicGain { get; private set; } = 1f;
        public float CurrentAmbienceGain { get; private set; } = 1f;

        public void BeginDuck()
        {
            CaptureBaselinesOnce();
            _targetDucked = true;
        }

        public void EndDuck()
        {
            _targetDucked = false;
        }

        public void ResetDuckImmediate()
        {
            _targetDucked = false;
            _blend = 0f;
            _tickAccumulator = 0f;
            ApplyCurrentBlend();
        }

        /// <summary>
        /// Refreshes cached baseline volumes/dB values only when not actively ducked.
        /// Call after user changes Music/Ambience volume sliders while idle.
        /// </summary>
        public void RefreshBaselines()
        {
            if (IsDucked) return;
            _baselinesCaptured = false;
            CaptureBaselinesOnce();
        }

        private void Update()
        {
            if (!_targetDucked && _blend <= 0f)
            {
                return;
            }

            float stepInterval = updateRateHz > 0f ? 1f / updateRateHz : Time.unscaledDeltaTime;
            _tickAccumulator += Time.unscaledDeltaTime;

            if (_tickAccumulator < stepInterval)
            {
                return;
            }

            while (_tickAccumulator >= stepInterval)
            {
                _tickAccumulator -= stepInterval;
                StepBlend(stepInterval);
            }

            ApplyCurrentBlend();
        }

        private void StepBlend(float dt)
        {
            float target = _targetDucked ? 1f : 0f;
            float duration = _targetDucked ? Mathf.Max(fadeInDuration, 0.01f) : Mathf.Max(releaseDuration, 0.01f);
            float delta = dt / duration;
            _blend = Mathf.MoveTowards(_blend, target, delta);
        }

        private void CaptureBaselinesOnce()
        {
            if (_baselinesCaptured)
            {
                return;
            }

            _musicBaseVolumes.Clear();
            if (musicSources != null)
            {
                for (int i = 0; i < musicSources.Count; i++)
                {
                    AudioSource src = musicSources[i];
                    if (src != null && !_musicBaseVolumes.ContainsKey(src))
                    {
                        _musicBaseVolumes[src] = src.volume;
                    }
                }
            }

            _ambienceBaseVolumes.Clear();
            if (ambienceSources != null)
            {
                for (int i = 0; i < ambienceSources.Count; i++)
                {
                    AudioSource src = ambienceSources[i];
                    if (src != null && !_ambienceBaseVolumes.ContainsKey(src))
                    {
                        _ambienceBaseVolumes[src] = src.volume;
                    }
                }
            }

            _hasMusicMixerBase = false;
            _hasAmbienceMixerBase = false;
            if (audioMixer != null)
            {
                if (!string.IsNullOrEmpty(musicMixerParam) &&
                    audioMixer.GetFloat(musicMixerParam, out float musicDb))
                {
                    _musicBaseMixerDb = musicDb;
                    _hasMusicMixerBase = true;
                }

                if (!string.IsNullOrEmpty(ambienceMixerParam) &&
                    audioMixer.GetFloat(ambienceMixerParam, out float ambienceDb))
                {
                    _ambienceBaseMixerDb = ambienceDb;
                    _hasAmbienceMixerBase = true;
                }
            }

            _baselinesCaptured = true;
        }

        private void ApplyCurrentBlend()
        {
            float curve = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_blend));
            CurrentMusicGain = Mathf.Lerp(1f, musicDuckGain, curve);
            CurrentAmbienceGain = Mathf.Lerp(1f, ambienceDuckGain, curve);

            foreach (KeyValuePair<AudioSource, float> kvp in _musicBaseVolumes)
            {
                if (kvp.Key != null)
                {
                    kvp.Key.volume = kvp.Value * CurrentMusicGain;
                }
            }

            foreach (KeyValuePair<AudioSource, float> kvp in _ambienceBaseVolumes)
            {
                if (kvp.Key != null)
                {
                    kvp.Key.volume = kvp.Value * CurrentAmbienceGain;
                }
            }

            if (audioMixer != null)
            {
                if (_hasMusicMixerBase && !string.IsNullOrEmpty(musicMixerParam))
                {
                    float gainDb = LinearGainToDb(CurrentMusicGain);
                    audioMixer.SetFloat(musicMixerParam, _musicBaseMixerDb + gainDb);
                }

                if (_hasAmbienceMixerBase && !string.IsNullOrEmpty(ambienceMixerParam))
                {
                    float gainDb = LinearGainToDb(CurrentAmbienceGain);
                    audioMixer.SetFloat(ambienceMixerParam, _ambienceBaseMixerDb + gainDb);
                }
            }
        }

        public static float LinearGainToDb(float gain)
        {
            return 20f * Mathf.Log10(Mathf.Max(gain, 0.0001f));
        }

        private void OnDisable()
        {
            ResetDuckImmediate();
        }

        private void OnDestroy()
        {
            ResetDuckImmediate();
        }
    }
}
