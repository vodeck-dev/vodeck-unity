# VODeck Runtime for Unity (`com.vodeck.runtime`)

MIT-licensed Unity package for playing dialogue voice-over by line ID. It looks up clips in O(1), lazy-loads from a JSON manifest with an LRU cache to avoid boot-time RAM spikes, and ducks `Music` and `Ambience` with a 60 Hz `Mathf.SmoothStep` curve.

Use it completely standalone with any folder of `.ogg` or `.wav` files. You do not need the VODeck desktop app to ship your game.

## Install

Choose one:

- **Unity Package Manager (Git URL):** Open **Window -> Package Manager -> `+` -> Add package from git URL...** and paste:
  ```text
  https://github.com/vodeck-dev/vodeck-unity.git
  ```
- **OpenUPM:** Once published, run `openupm add com.vodeck.runtime`.
- **Local folder / disk:** Copy this repo to `Packages/com.vodeck.runtime/`, or use **Add package from disk...** and pick `package.json`.

Requires Unity `2021.3` or newer.

## Standalone Setup

### 1. Put Audio Clips in `Resources/VO/mastered/`

```text
Assets/
  Resources/
    VO/
      mastered/
        tav_01.ogg
        tav_02.ogg
        vodeck_manifest.json   # Optional; turns on lazy LRU loading, lip-sync & bark pools
```

With `vodeck_manifest.json` present, `VODeckClipIndex` loads clips on demand and keeps up to `maxCachedClips` (`32` by default) in RAM. Without a manifest, it falls back to `Resources.LoadAll<AudioClip>(resourcesFolder)`.

For large projects that use Addressables instead of `Resources/`, register clips yourself with `clipIndex.RegisterClip(lineId, audioClip)` or `clipIndex.RegisterClips(clips)`.

### 2. Wire Your Persistent Audio GameObject

Add these components to one GameObject:

- `AudioSource` (route Output to your `Dialogue` `AudioMixerGroup` if you use one)
- `VODeckClipIndex` (`resourcesFolder = "VO/mastered"`, `useManifestLazyLoading = true`)
- `VODeckAudioSourceDucker` (assign direct `Music Sources` / `Ambience Sources`, or set an `AudioMixer` with exposed `MusicVolume` and `AmbienceVolume` parameters)
- `VODeckPlayer`

**Optional FMOD Studio ducking:** Add `VODeckFmodDucker` and add `VODECK_FMOD` under **Project Settings -> Player -> Scripting Define Symbols**. Without that define, `VODeckFmodDucker` compiles as a safe no-op so projects without FMOD still build cleanly.

## C# Usage

```csharp
using UnityEngine;
using VODeck.Runtime;

public class DialogueAudioController : MonoBehaviour
{
    [SerializeField] private VODeckPlayer voPlayer;

    private void OnEnable()
    {
        voPlayer.OnLineStarted += HandleStarted;
        voPlayer.OnLineFinished += HandleFinished;
        voPlayer.OnVisemeChanged += HandleViseme;
    }

    private void OnDisable()
    {
        voPlayer.OnLineStarted -= HandleStarted;
        voPlayer.OnLineFinished -= HandleFinished;
        voPlayer.OnVisemeChanged -= HandleViseme;
    }

    public void PlayDialogueLine(string lineId) => voPlayer.PlayLine(lineId);
    public void PlayHitBark() => voPlayer.PlayBarkPool("guard_hit");
    public void SkipDialogue() => voPlayer.StopLine();

    private void HandleStarted(string lineId) => Debug.Log($"Started {lineId}");
    private void HandleFinished(string lineId) => Debug.Log($"Finished {lineId}");
    private void HandleViseme(string shape) => Debug.Log($"Viseme {shape}");
}
```

## Optional `vodeck_manifest.json` Schema

Generate this JSON with your own pipeline or export it from VODeck. Add `vodeck_manifest_ja.json` (etc.) to switch languages at runtime via `voPlayer.SetLanguage("ja")`.

```json
{
  "schema_version": 1,
  "project": "my_game",
  "language": "en",
  "fps": 30,
  "entries": [
    {
      "line_id": "tav_01",
      "speaker": "Innkeeper",
      "scene": "tavern",
      "bark_group": "",
      "text": "Pull up a stool, traveler.",
      "rel_path": "tav_01.ogg",
      "resource_key": "tav_01",
      "duration_s": 2.4,
      "interrupt_cue_ms": -1,
      "mouth_flap_30hz": [0.0, 0.25, 0.58, 0.12, 0.0],
      "visemes": [
        { "start_s": 0.0, "end_s": 0.12, "shape": "B" }
      ],
      "words": [
        { "word": "Pull", "start_s": 0.0, "end_s": 0.18 }
      ]
    }
  ]
}
```

## Ink & Yarn Spinner Samples

Import **Ink & Yarn Spinner Integration Examples** from Package Manager (`Samples~/InkAndYarnExamples`):

- **`InkVODeckBridge.cs`:** Pass `story.currentTags` after `story.Continue()` to `PlayFromInkTags(...)`. Reads `#id:tav_01` or `#LOC_001` tags.
- **`YarnVODeckBridge.cs`:** Call `PlayYarnLine(dialogueLine.TextID)` from your `DialogueViewBase.RunLine`. Strips an optional `line:` prefix.

## Optional Editor Bridge

Open **Window -> VODeck -> Live Dialogue Bridge** to check QA status or focus a line ID in a running VODeck desktop instance on `http://127.0.0.1:17835`. Nothing runs in the background or leaves localhost.

## Pairing with VODeck Desktop (Commercial Disclosure)

This UPM package is free and MIT-licensed. It pairs directly with **VODeck**, our paid Windows desktop workstation for game voice-over production (splitting long actor recordings by spoken words, stamping stable `#id` tags into `.ink`/`.yarn` files in place, flagging misreads and clipping offline, leveling clips, and exporting `vodeck_manifest.json`).

- **Free Trial:** Up to 15 lines at 48 kHz plus the Tavern Demo.
- **Paid Licenses:** $69 Indie, $199 1-Seat Studio, or $499 5-Seat Studio (one-time purchase).
- **Unity workflow page:** [https://vodeck.dev/for-unity/](https://vodeck.dev/for-unity/?utm_source=openupm&utm_medium=readme&utm_campaign=exp_sidecars)

## License

MIT. See [LICENSE](LICENSE).
