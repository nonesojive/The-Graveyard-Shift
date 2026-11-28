using GraveyardShift.Data;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The feedback button's config (owner, 2026-11-25): makes Resources/FeedbackConfig.asset if it is missing (every
    /// build and the scene build call it). Paste the Google Apps Script web app address (Docs/feedback-setup.md) into its
    /// Endpoint Url; until then feedback is only saved on the player's machine.
    /// </summary>
    public static class FeedbackSetup
    {
        public const string AssetPath = "Assets/_Game/Resources/FeedbackConfig.asset";

        [MenuItem("Graveyard Shift/Feedback/Select Feedback Config", priority = 230)]
        static void Select() => Selection.activeObject = EnsureConfig();

        public static FeedbackConfig EnsureConfig()
        {
            var c = AssetDatabase.LoadAssetAtPath<FeedbackConfig>(AssetPath);
            if (c != null) return c;
            c = ScriptableObject.CreateInstance<FeedbackConfig>();
            AssetDatabase.CreateAsset(c, AssetPath);
            AssetDatabase.SaveAssets();
            Debug.Log("[Feedback] created " + AssetPath + " (no endpoint yet: feedback is saved locally only)");
            return c;
        }

        /// <summary>Logs where this build's feedback goes, so a release without an address is noticed.</summary>
        public static void Report()
        {
            var c = EnsureConfig();
            if (string.IsNullOrWhiteSpace(c.endpointUrl))
                Debug.LogWarning("[Feedback] no endpoint set in " + AssetPath + ": this build keeps feedback on the player's machine only (Docs/feedback-setup.md)");
            else Debug.Log("[Feedback] this build sends feedback to " + c.endpointUrl);
        }
    }
}
