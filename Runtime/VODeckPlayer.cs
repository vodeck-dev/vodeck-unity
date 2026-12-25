using System;
using UnityEngine;

namespace VODeck.Runtime
{
    /// <summary>
    /// Coordinates O(1) line_id lookup via VODeckClipIndex, playback on a Dialogue AudioSource,
    /// and 60 Hz SmoothStep ducking via VODeckAudioSourceDucker and/or VODeckFmodDucker.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class VODeckPlayer : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private VODeckClipIndex clipIndex;
        [SerializeField] private AudioSource dialogueSource;
        [SerializeField] private VODeckAudioSourceDucker audioSourceDucker;
        [SerializeField] private VODeckFmodDucker fmodDucker;

        [Header("Playback Options")]
        [SerializeField] private bool logMissingLineIds = true;

        private bool _isPlayingLine;
        private string _currentLineId = string.Empty;

        public event Action<string> OnLineStarted;
        public event Action<string> OnLineFinished;
        public event Action<float> OnMouthOpenChanged;
        public event Action<string> OnVisemeChanged;
        public event Action<int, string> OnWordSpoken;

        private float[] _activeMouthCurve;
        private VODeckVisemeCue[] _activeVisemes;
        private VODeckWordCue[] _activeWords;
        private string _activeSubtitleText = string.Empty;
        private string _lastVisemeShape = "X";
        private int _lastWordIndex = -1;
        private int _activeMouthFps = 30;
        private readonly System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<string>> _barkBags =
            new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<string>>(StringComparer.OrdinalIgnoreCase);
        private readonly System.Collections.Generic.Dictionary<string, string> _lastBarkPlayed =
            new System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly System.Random _barkRng = new System.Random();

        public bool IsPlaying => _isPlayingLine && dialogueSource != null && dialogueSource.isPlaying;
        public string CurrentLineId => _isPlayingLine ? _currentLineId : string.Empty;
        public string CurrentSubtitleText => _isPlayingLine ? _activeSubtitleText : string.Empty;
        public string CurrentVisemeShape => _isPlayingLine ? _lastVisemeShape : "X";

        public bool SetLanguage(string langCode)
        {
            StopLine();
            _barkBags.Clear();
            _lastBarkPlayed.Clear();
            return clipIndex != null && clipIndex.SetLanguage(langCode);
        }

        /// <summary>
        /// Plays a random variation from a systemic bark pool using a no-repeat shuffle bag.
        /// </summary>
        public bool PlayBarkPool(string barkGroup)
        {
            if (clipIndex == null || string.IsNullOrWhiteSpace(barkGroup))
            {
                return false;
            }
            string key = barkGroup.Trim();
            if (!_barkBags.TryGetValue(key, out var bag) || bag.Count == 0)
            {
                bag = clipIndex.GetBarkPoolLineIds(key);
                if (bag.Count == 0)
                {
                    return false;
                }
                for (int i = bag.Count - 1; i > 0; i--)
                {
                    int j = _barkRng.Next(i + 1);
                    string tmp = bag[i];
                    bag[i] = bag[j];
                    bag[j] = tmp;
                }
                if (bag.Count > 1 && _lastBarkPlayed.TryGetValue(key, out string prev) &&
                    string.Equals(bag[bag.Count - 1], prev, StringComparison.OrdinalIgnoreCase))
                {
                    string tmp = bag[0];
                    bag[0] = bag[bag.Count - 1];
                    bag[bag.Count - 1] = tmp;
                }
                _barkBags[key] = bag;
            }
            string picked = bag[bag.Count - 1];
            bag.RemoveAt(bag.Count - 1);
            _lastBarkPlayed[key] = picked;
            return PlayLine(picked);
        }

        private void Awake()
        {
            if (dialogueSource == null)
            {
                dialogueSource = GetComponent<AudioSource>();
            }

            if (clipIndex == null)
            {
                clipIndex = GetComponent<VODeckClipIndex>();
            }

            if (audioSourceDucker == null)
            {
                audioSourceDucker = GetComponent<VODeckAudioSourceDucker>();
            }

            if (fmodDucker == null)
            {
                fmodDucker = GetComponent<VODeckFmodDucker>();
            }
        }

        /// <summary>
        /// Plays the voice line associated with lineId and activates Music/Ambience ducking.
        /// Overlapping calls cleanly replace the current clip without resetting ducker baselines.
        /// </summary>
        public bool PlayLine(string lineId)
        {
            string normalized = VODeckClipIndex.NormalizeLineId(lineId);
            if (string.IsNullOrEmpty(normalized))
            {
                return false;
            }

            if (clipIndex == null || !clipIndex.TryGetClip(normalized, out AudioClip clip))
            {
                if (logMissingLineIds)
                {
                    Debug.LogWarning($"[VODeckPlayer] No AudioClip indexed for line_id '{normalized}'.");
                }
                return false;
            }

            return PlayClip(clip, normalized);
        }

        /// <summary>
        /// Plays an explicit AudioClip directly through the dialogue source with ducking.
        /// </summary>
        public bool PlayClip(AudioClip clip, string lineId = null)
        {
            if (clip == null || dialogueSource == null)
            {
                return false;
            }

            if (dialogueSource.isPlaying)
            {
                dialogueSource.Stop();
            }
            if (_isPlayingLine)
            {
                OnMouthOpenChanged?.Invoke(0f);
                if (_lastVisemeShape != "X")
                {
                    _lastVisemeShape = "X";
                    OnVisemeChanged?.Invoke("X");
                }
            }

            _currentLineId = string.IsNullOrEmpty(lineId) ? clip.name : lineId;
            _isPlayingLine = true;
            _activeMouthCurve = null;
            _activeVisemes = null;
            _activeWords = null;
            _activeSubtitleText = string.Empty;
            _lastVisemeShape = "X";
            _lastWordIndex = -1;
            if (clipIndex != null && clipIndex.TryGetManifestEntry(_currentLineId, out VODeckManifestEntry entry))
            {
                _activeMouthCurve = entry.mouth_flap_30hz;
                _activeVisemes = entry.visemes;
                _activeWords = entry.words;
                _activeSubtitleText = entry.text ?? string.Empty;
                _activeMouthFps = clipIndex.ManifestFps > 0 ? clipIndex.ManifestFps : 30;
            }

            dialogueSource.clip = clip;
            dialogueSource.Play();

            if (audioSourceDucker != null)
            {
                audioSourceDucker.BeginDuck();
            }

            if (fmodDucker != null)
            {
                fmodDucker.BeginDuck();
            }

            OnLineStarted?.Invoke(_currentLineId);
            return true;
        }

        /// <summary>
        /// Stops any active dialogue line and releases Music/Ambience ducking smoothly.
        /// </summary>
        public void StopLine()
        {
            if (dialogueSource != null && dialogueSource.isPlaying)
            {
                dialogueSource.Stop();
            }

            CompletePlayback();
        }

        private void Update()
        {
            if (!_isPlayingLine)
            {
                return;
            }

            if (dialogueSource == null || !dialogueSource.isPlaying)
            {
                CompletePlayback();
                return;
            }

            float t = dialogueSource.time;
            if (_activeMouthCurve != null && _activeMouthCurve.Length > 0)
            {
                int idx = Mathf.Clamp((int)(t * _activeMouthFps), 0, _activeMouthCurve.Length - 1);
                OnMouthOpenChanged?.Invoke(_activeMouthCurve[idx]);
            }
            if (_activeVisemes != null && _activeVisemes.Length > 0)
            {
                string shape = "X";
                for (int i = 0; i < _activeVisemes.Length; i++)
                {
                    if (t >= _activeVisemes[i].start_s && t < _activeVisemes[i].end_s)
                    {
                        shape = string.IsNullOrEmpty(_activeVisemes[i].shape) ? "X" : _activeVisemes[i].shape;
                        break;
                    }
                }
                if (shape != _lastVisemeShape)
                {
                    _lastVisemeShape = shape;
                    OnVisemeChanged?.Invoke(shape);
                }
            }
            if (_activeWords != null && _activeWords.Length > 0)
            {
                for (int i = 0; i < _activeWords.Length; i++)
                {
                    if (t >= _activeWords[i].start_s && t <= _activeWords[i].end_s)
                    {
                        if (i != _lastWordIndex)
                        {
                            _lastWordIndex = i;
                            OnWordSpoken?.Invoke(i, _activeWords[i].word ?? string.Empty);
                        }
                        break;
                    }
                }
            }
        }

        private void CompletePlayback()
        {
            if (!_isPlayingLine)
            {
                return;
            }

            string finishedId = _currentLineId;
            _isPlayingLine = false;
            _currentLineId = string.Empty;
            _activeMouthCurve = null;
            _activeVisemes = null;
            _activeWords = null;
            _activeSubtitleText = string.Empty;
            _lastWordIndex = -1;
            OnMouthOpenChanged?.Invoke(0f);
            if (_lastVisemeShape != "X")
            {
                _lastVisemeShape = "X";
                OnVisemeChanged?.Invoke("X");
            }

            if (audioSourceDucker != null)
            {
                audioSourceDucker.EndDuck();
            }

            if (fmodDucker != null)
            {
                fmodDucker.EndDuck();
            }

            OnLineFinished?.Invoke(finishedId);
        }

        private void OnDisable()
        {
            StopLine();
        }
    }
}
