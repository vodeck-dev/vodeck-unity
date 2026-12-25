using UnityEngine;
using VODeck.Runtime;

namespace VODeck.Samples
{
    /// <summary>
    /// Drop-in Yarn Spinner integration helper for VODeckPlayer.
    /// Wire Yarn Spinner's LocalizedLine.TextID (stripping an optional "line:" prefix) to PlayYarnLine().
    /// </summary>
    public sealed class YarnVODeckBridge : MonoBehaviour
    {
        [SerializeField] private VODeckPlayer voPlayer;

        /// <summary>
        /// Call from your DialogueViewBase.RunLine(LocalizedLine dialogueLine, ...) implementation
        /// with dialogueLine.TextID.
        /// </summary>
        public bool PlayYarnLine(string textId)
        {
            if (voPlayer == null || string.IsNullOrWhiteSpace(textId))
            {
                return false;
            }

            string normalized = textId.Trim();
            if (normalized.StartsWith("line:", System.StringComparison.OrdinalIgnoreCase))
            {
                normalized = normalized.Substring(5).Trim();
            }

            return voPlayer.PlayLine(normalized);
        }

        public void InterruptYarnLine()
        {
            if (voPlayer != null)
            {
                voPlayer.StopLine();
            }
        }
    }
}
