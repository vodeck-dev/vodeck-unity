# Changelog

## 2.0.0 (2026-12-25)

- Aligned standalone MIT UPM package (`com.vodeck.runtime`) with VODeck `v2.0.0`.
- `VODeckClipIndex`: O(1) case-insensitive lookup, manifest-driven lazy `Resources.Load` with LRU eviction (`maxCachedClips = 32`), runtime `SetLanguage()`, and fallback to `Resources.LoadAll`.
- `VODeckPlayer`: `PlayLine`, `PlayClip`, `PlayBarkPool` (no-repeat shuffle bag), `StopLine`, plus `OnLineStarted`, `OnLineFinished`, `OnMouthOpenChanged`, `OnVisemeChanged`, and `OnWordSpoken` events.
- `VODeckAudioSourceDucker` and optional `VODeckFmodDucker` (`VODECK_FMOD` define): 60 Hz `SmoothStep` ducking with one-time baseline capture.
- `VODeckEditorBridgeWindow`: optional Editor window talking to `http://127.0.0.1:17835`.
- Samples: `InkVODeckBridge` and `YarnVODeckBridge` under `Samples~/InkAndYarnExamples`.
- Added OpenUPM-ready `package.json` metadata (`author`, `homepage`, `repository`).
