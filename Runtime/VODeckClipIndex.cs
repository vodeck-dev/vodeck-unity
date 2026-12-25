using System;
using System.Collections.Generic;
using UnityEngine;

namespace VODeck.Runtime
{
    [Serializable]
    public sealed class VODeckVisemeCue
    {
        public float start_s;
        public float end_s;
        public string shape;
    }

    [Serializable]
    public sealed class VODeckWordCue
    {
        public string word;
        public float start_s;
        public float end_s;
    }

    [Serializable]
    public sealed class VODeckManifestEntry
    {
        public string line_id;
        public string speaker;
        public string scene;
        public string bark_group;
        public string text;
        public string rel_path;
        public string resource_key;
        public float duration_s;
        public int interrupt_cue_ms = -1;
        public float[] mouth_flap_30hz;
        public VODeckVisemeCue[] visemes;
        public VODeckWordCue[] words;
    }

    [Serializable]
    public sealed class VODeckManifest
    {
        public int schema_version;
        public string project;
        public string language;
        public int fps = 30;
        public VODeckManifestEntry[] entries;
    }

    /// <summary>
    /// Thread-safe, O(1) case-insensitive index mapping VODeck line_id strings to Unity AudioClips.
    /// Supports lazy manifest-driven Resources.Load with LRU eviction (zero boot-time RAM spike)
    /// and falls back to Resources.LoadAll when vodeck_manifest.json is absent.
    /// </summary>
    public sealed class VODeckClipIndex : MonoBehaviour
    {
        [Header("Resources Lookup")]
        [Tooltip("Path relative to a Unity Resources/ folder containing mastered line_id clips (e.g. VO/mastered).")]
        [SerializeField] private string resourcesFolder = "VO/mastered";

        [Tooltip("Automatically index clips or manifest on Awake (main thread).")]
        [SerializeField] private bool loadOnAwake = true;

        [Tooltip("Lazy-load AudioClips on demand using vodeck_manifest.json to prevent boot-time RAM spikes.")]
        [SerializeField] private bool useManifestLazyLoading = true;

        [Tooltip("Maximum AudioClips retained in RAM when lazy-loading (LRU eviction).")]
        [SerializeField] private int maxCachedClips = 32;

        [Header("Manual Clip Registration (Optional)")]
        [SerializeField] private List<AudioClip> preloadedClips = new List<AudioClip>();

        private readonly object _writeLock = new object();
        private Dictionary<string, AudioClip> _mutableIndex =
            new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);

        private volatile Dictionary<string, AudioClip> _snapshot =
            new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);

        private Dictionary<string, VODeckManifestEntry> _manifestEntries =
            new Dictionary<string, VODeckManifestEntry>(StringComparer.OrdinalIgnoreCase);
        private readonly LinkedList<string> _lruOrder = new LinkedList<string>();
        private readonly Dictionary<string, LinkedListNode<string>> _lruNodes =
            new Dictionary<string, LinkedListNode<string>>(StringComparer.OrdinalIgnoreCase);
        private int _manifestFps = 30;
        private string _activeLanguage = string.Empty;
        private bool _lastRequestedLanguageLoaded;

        public int ManifestFps => _manifestFps;
        public string ActiveLanguage => _activeLanguage;

        /// <summary>
        /// Switches the active localization manifest (e.g. "ja", "fr", "de") by loading
        /// vodeck_manifest_{langCode}.json from ResourcesFolder. Pass empty/null for default manifest.
        /// </summary>
        public bool SetLanguage(string langCode)
        {
            _activeLanguage = string.IsNullOrWhiteSpace(langCode) ? string.Empty : langCode.Trim().ToLowerInvariant();
            ReloadFromResources();
            return _lastRequestedLanguageLoaded;
        }

        public string ResourcesFolder
        {
            get => resourcesFolder;
            set => resourcesFolder = value ?? string.Empty;
        }

        public int Count => _snapshot.Count;

        private void Awake()
        {
            if (loadOnAwake)
            {
                ReloadFromResources();
            }
            else
            {
                RebuildFromPreloadedOnly();
            }
        }

        /// <summary>
        /// Indexes vodeck_manifest.json lazily (zero boot RAM spike) or falls back to Resources.LoadAll.
        /// MUST be called from the Unity main thread.
        /// </summary>
        public void ReloadFromResources()
        {
            _lastRequestedLanguageLoaded = false;
            string folder = string.IsNullOrWhiteSpace(resourcesFolder) ? string.Empty : resourcesFolder.Trim().TrimEnd('/');
            if (useManifestLazyLoading && !string.IsNullOrEmpty(folder))
            {
                string manifestName = string.IsNullOrEmpty(_activeLanguage)
                    ? "vodeck_manifest"
                    : "vodeck_manifest_" + _activeLanguage;
                TextAsset manifestAsset = Resources.Load<TextAsset>(folder + "/" + manifestName);
                bool exactMatch = manifestAsset != null;
                if (manifestAsset == null && !string.IsNullOrEmpty(_activeLanguage))
                {
                    manifestAsset = Resources.Load<TextAsset>(folder + "/vodeck_manifest");
                }
                if (manifestAsset != null && !string.IsNullOrEmpty(manifestAsset.text))
                {
                    VODeckManifest parsed = JsonUtility.FromJson<VODeckManifest>(manifestAsset.text);
                    if (parsed != null && parsed.entries != null && parsed.entries.Length > 0)
                    {
                        lock (_writeLock)
                        {
                            foreach (string cachedKey in _lruOrder)
                            {
                                if (_mutableIndex.TryGetValue(cachedKey, out AudioClip oldClip) && oldClip != null)
                                {
                                    Resources.UnloadAsset(oldClip);
                                }
                            }
                            _manifestFps = parsed.fps > 0 ? parsed.fps : 30;
                            _manifestEntries = new Dictionary<string, VODeckManifestEntry>(StringComparer.OrdinalIgnoreCase);
                            for (int i = 0; i < parsed.entries.Length; i++)
                            {
                                VODeckManifestEntry e = parsed.entries[i];
                                if (e == null || string.IsNullOrWhiteSpace(e.line_id)) continue;
                                _manifestEntries[NormalizeLineId(e.line_id)] = e;
                            }
                            _lruOrder.Clear();
                            _lruNodes.Clear();
                        }
                        _lastRequestedLanguageLoaded = exactMatch;
                        RebuildFromPreloadedOnly();
                        return;
                    }
                }
            }

            AudioClip[] loaded = string.IsNullOrEmpty(folder)
                ? Array.Empty<AudioClip>()
                : Resources.LoadAll<AudioClip>(folder);

            lock (_writeLock)
            {
                _manifestEntries.Clear();
                _lruOrder.Clear();
                _lruNodes.Clear();
                var next = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);

                if (loaded != null)
                {
                    for (int i = 0; i < loaded.Length; i++)
                    {
                        AudioClip clip = loaded[i];
                        if (clip == null) continue;
                        string key = NormalizeLineId(clip.name);
                        if (!string.IsNullOrEmpty(key))
                        {
                            next[key] = clip;
                        }
                    }
                }

                if (preloadedClips != null)
                {
                    for (int i = 0; i < preloadedClips.Count; i++)
                    {
                        AudioClip clip = preloadedClips[i];
                        if (clip == null) continue;
                        string key = NormalizeLineId(clip.name);
                        if (!string.IsNullOrEmpty(key))
                        {
                            next[key] = clip;
                        }
                    }
                }

                _mutableIndex = next;
                _snapshot = new Dictionary<string, AudioClip>(next, StringComparer.OrdinalIgnoreCase);
            }
        }

        private void RebuildFromPreloadedOnly()
        {
            lock (_writeLock)
            {
                var next = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
                if (preloadedClips != null)
                {
                    for (int i = 0; i < preloadedClips.Count; i++)
                    {
                        AudioClip clip = preloadedClips[i];
                        if (clip == null) continue;
                        string key = NormalizeLineId(clip.name);
                        if (!string.IsNullOrEmpty(key))
                        {
                            next[key] = clip;
                        }
                    }
                }

                _mutableIndex = next;
                _snapshot = new Dictionary<string, AudioClip>(next, StringComparer.OrdinalIgnoreCase);
            }
        }

        /// <summary>
        /// Registers or replaces a single clip for the given lineId (O(1) lookup after snapshot publish).
        /// </summary>
        public void RegisterClip(string lineId, AudioClip clip)
        {
            string key = NormalizeLineId(lineId);
            if (string.IsNullOrEmpty(key) || clip == null)
            {
                return;
            }

            lock (_writeLock)
            {
                _mutableIndex[key] = clip;
                _snapshot = new Dictionary<string, AudioClip>(_mutableIndex, StringComparer.OrdinalIgnoreCase);
            }
        }

        /// <summary>
        /// Batch-registers clips using each clip's name as its line_id.
        /// </summary>
        public void RegisterClips(IEnumerable<AudioClip> clips)
        {
            if (clips == null) return;

            lock (_writeLock)
            {
                foreach (AudioClip clip in clips)
                {
                    if (clip == null) continue;
                    string key = NormalizeLineId(clip.name);
                    if (!string.IsNullOrEmpty(key))
                    {
                        _mutableIndex[key] = clip;
                    }
                }

                _snapshot = new Dictionary<string, AudioClip>(_mutableIndex, StringComparer.OrdinalIgnoreCase);
            }
        }

        public bool UnregisterClip(string lineId)
        {
            string key = NormalizeLineId(lineId);
            if (string.IsNullOrEmpty(key)) return false;

            lock (_writeLock)
            {
                if (!_mutableIndex.Remove(key)) return false;
                _snapshot = new Dictionary<string, AudioClip>(_mutableIndex, StringComparer.OrdinalIgnoreCase);
                return true;
            }
        }

        public void Clear()
        {
            lock (_writeLock)
            {
                _mutableIndex.Clear();
                _snapshot = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
            }
        }

        /// <summary>
        /// O(1) clip lookup by line_id (case-insensitive), lazy-loading from vodeck_manifest.json with LRU eviction.
        /// </summary>
        public bool TryGetClip(string lineId, out AudioClip clip)
        {
            string key = NormalizeLineId(lineId);
            if (string.IsNullOrEmpty(key))
            {
                clip = null;
                return false;
            }

            Dictionary<string, AudioClip> current = _snapshot;
            if (current.TryGetValue(key, out clip) && clip != null)
            {
                TouchLru(key);
                return true;
            }

            if (_manifestEntries.TryGetValue(key, out VODeckManifestEntry entry) && entry != null)
            {
                string rKey = !string.IsNullOrEmpty(entry.resource_key)
                    ? entry.resource_key
                    : StripAudioExtension(entry.rel_path);
                if (!string.IsNullOrEmpty(rKey))
                {
                    string folder = string.IsNullOrWhiteSpace(resourcesFolder) ? string.Empty : resourcesFolder.Trim().TrimEnd('/');
                    string resPath = string.IsNullOrEmpty(folder) ? rKey : folder + "/" + rKey;
                    AudioClip lazy = Resources.Load<AudioClip>(resPath);
                    if (lazy != null)
                    {
                        CacheLazyClip(key, lazy);
                        clip = lazy;
                        return true;
                    }
                }
            }

            clip = null;
            return false;
        }

        public bool TryGetManifestEntry(string lineId, out VODeckManifestEntry entry)
        {
            string key = NormalizeLineId(lineId);
            if (string.IsNullOrEmpty(key))
            {
                entry = null;
                return false;
            }
            return _manifestEntries.TryGetValue(key, out entry) && entry != null;
        }

        private void TouchLru(string key)
        {
            lock (_writeLock)
            {
                if (_lruNodes.TryGetValue(key, out LinkedListNode<string> node))
                {
                    _lruOrder.Remove(node);
                    _lruOrder.AddFirst(node);
                }
            }
        }

        private void CacheLazyClip(string key, AudioClip clip)
        {
            int cap = Math.Max(4, maxCachedClips);
            lock (_writeLock)
            {
                _mutableIndex[key] = clip;
                if (_lruNodes.TryGetValue(key, out LinkedListNode<string> existing))
                {
                    _lruOrder.Remove(existing);
                    _lruOrder.AddFirst(existing);
                }
                else
                {
                    _lruNodes[key] = _lruOrder.AddFirst(key);
                }

                while (_lruOrder.Count > cap)
                {
                    LinkedListNode<string> last = _lruOrder.Last;
                    if (last == null) break;
                    string evictKey = last.Value;
                    _lruOrder.RemoveLast();
                    _lruNodes.Remove(evictKey);
                    if (_mutableIndex.TryGetValue(evictKey, out AudioClip evicted))
                    {
                        _mutableIndex.Remove(evictKey);
                        if (evicted != null) Resources.UnloadAsset(evicted);
                    }
                }
                _snapshot = new Dictionary<string, AudioClip>(_mutableIndex, StringComparer.OrdinalIgnoreCase);
            }
        }

        public bool HasClip(string lineId)
        {
            return TryGetClip(lineId, out _);
        }

        public List<string> GetBarkPoolLineIds(string barkGroup)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(barkGroup))
            {
                return result;
            }
            string target = barkGroup.Trim();
            foreach (var kv in _manifestEntries)
            {
                if (kv.Value != null &&
                    !string.IsNullOrEmpty(kv.Value.bark_group) &&
                    string.Equals(kv.Value.bark_group.Trim(), target, StringComparison.OrdinalIgnoreCase))
                {
                    result.Add(kv.Key);
                }
            }
            return result;
        }

        public static string NormalizeLineId(string lineId)
        {
            return string.IsNullOrWhiteSpace(lineId) ? string.Empty : lineId.Trim();
        }

        private static string StripAudioExtension(string relPath)
        {
            if (string.IsNullOrWhiteSpace(relPath)) return string.Empty;
            string clean = relPath.Trim().Replace('\\', '/');
            int dot = clean.LastIndexOf('.');
            int slash = clean.LastIndexOf('/');
            if (dot > slash && dot > 0)
            {
                return clean.Substring(0, dot);
            }
            return clean;
        }
    }
}
