using UnityEngine;

namespace VODeck.Runtime
{
    /// <summary>
    /// Standalone MIT-licensed FMOD Studio bus ducking adapter for VODeck.
    /// Define VODECK_FMOD in Unity Player Settings -> Scripting Define Symbols to activate FMOD bus calls.
    /// Compiles cleanly as a safe no-op component when VODECK_FMOD is not defined.
    /// </summary>
    public sealed class VODeckFmodDucker : MonoBehaviour
    {
        [Header("FMOD Studio Bus Paths")]
        [SerializeField] private string musicBusPath = "bus:/Music";
        [SerializeField] private string ambienceBusPath = "bus:/Ambience";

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

        public bool IsDucked => _targetDucked || _blend > 0.0001f;
        public float CurrentMusicGain { get; private set; } = 1f;
        public float CurrentAmbienceGain { get; private set; } = 1f;

        private bool _targetDucked;
        private float _blend;
        private float _tickAccumulator;

#if VODECK_FMOD
        private bool _baselinesCaptured;
        private FMOD.Studio.Bus _musicBus;
        private bool _hasMusicBus;
        private float _musicBaseVolume = 1f;

        private FMOD.Studio.Bus _ambienceBus;
        private bool _hasAmbienceBus;
        private float _ambienceBaseVolume = 1f;
#endif

        public void BeginDuck()
        {
#if VODECK_FMOD
            CaptureBaselinesOnce();
#endif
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
                float target = _targetDucked ? 1f : 0f;
                float duration = _targetDucked ? Mathf.Max(fadeInDuration, 0.01f) : Mathf.Max(releaseDuration, 0.01f);
                _blend = Mathf.MoveTowards(_blend, target, stepInterval / duration);
            }

            ApplyCurrentBlend();
        }

        private void ApplyCurrentBlend()
        {
            float curve = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_blend));
            CurrentMusicGain = Mathf.Lerp(1f, musicDuckGain, curve);
            CurrentAmbienceGain = Mathf.Lerp(1f, ambienceDuckGain, curve);

#if VODECK_FMOD
            if (_hasMusicBus && _musicBus.isValid())
            {
                _musicBus.setVolume(_musicBaseVolume * CurrentMusicGain);
            }

            if (_hasAmbienceBus && _ambienceBus.isValid())
            {
                _ambienceBus.setVolume(_ambienceBaseVolume * CurrentAmbienceGain);
            }
#endif
        }

#if VODECK_FMOD
        private void CaptureBaselinesOnce()
        {
            if (_baselinesCaptured)
            {
                return;
            }

            _hasMusicBus = false;
            if (!string.IsNullOrEmpty(musicBusPath))
            {
                try
                {
                    _musicBus = FMODUnity.RuntimeManager.GetBus(musicBusPath);
                    if (_musicBus.isValid() && _musicBus.getVolume(out float vol) == FMOD.RESULT.OK)
                    {
                        _musicBaseVolume = vol;
                        _hasMusicBus = true;
                    }
                }
                catch
                {
                    _hasMusicBus = false;
                }
            }

            _hasAmbienceBus = false;
            if (!string.IsNullOrEmpty(ambienceBusPath))
            {
                try
                {
                    _ambienceBus = FMODUnity.RuntimeManager.GetBus(ambienceBusPath);
                    if (_ambienceBus.isValid() && _ambienceBus.getVolume(out float vol) == FMOD.RESULT.OK)
                    {
                        _ambienceBaseVolume = vol;
                        _hasAmbienceBus = true;
                    }
                }
                catch
                {
                    _hasAmbienceBus = false;
                }
            }

            _baselinesCaptured = true;
        }
#endif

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
