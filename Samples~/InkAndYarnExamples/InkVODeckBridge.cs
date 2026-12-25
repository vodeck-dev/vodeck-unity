using System.Collections.Generic;
using UnityEngine;
using VODeck.Runtime;

namespace VODeck.Samples
{
    /// <summary>
    /// Drop-in Ink integration helper for VODeckPlayer.
    /// Reads #id: tags (or #LOC_xxx tags) emitted on each Ink Story line and triggers VODeckPlayer.PlayLine().
    /// </summary>
    public sealed class InkVODeckBridge : MonoBehaviour
    {
        [SerializeField] private VODeckPlayer voPlayer;

        /// <summary>
        /// Pass story.currentTags after calling story.Continue().
        /// Supports "#id:tavern_001" or bare "#LOC_001" tag formats.
        /// </summary>
        public bool PlayFromInkTags(IReadOnlyList<string> currentTags)
        {
            if (voPlayer == null || currentTags == null)
            {
                return false;
            }

            for (int i = 0; i < currentTags.Count; i++)
            {
                string tag = currentTags[i];
                if (string.IsNullOrWhiteSpace(tag)) continue;

                string trimmed = tag.Trim();
                if (trimmed.StartsWith("id:", System.StringComparison.OrdinalIgnoreCase))
                {
                    string lineId = trimmed.Substring(3).Trim();
                    return voPlayer.PlayLine(lineId);
                }

                if (trimmed.StartsWith("LOC_", System.StringComparison.OrdinalIgnoreCase))
                {
                    return voPlayer.PlayLine(trimmed);
                }
            }

            return false;
        }
    }
}
