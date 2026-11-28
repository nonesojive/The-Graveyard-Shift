using UnityEngine;

namespace GraveyardShift.Data
{
    /// <summary>
    /// Where player feedback is sent (owner, 2026-11-25). <see cref="endpointUrl"/> is the Google Apps Script web app's
    /// address from Docs/feedback-setup.md (it ends in "/exec"); empty, feedback is only saved on the player's machine.
    /// Lives at Resources/FeedbackConfig.asset so the title and the game scene both find it without wiring. The address
    /// ships inside the game, so it is public: the script drops oversized, empty and repeated posts.
    /// </summary>
    [CreateAssetMenu(menuName = "Graveyard Shift/Feedback Config", fileName = "FeedbackConfig")]
    public sealed class FeedbackConfig : ScriptableObject
    {
        public const string ResourcePath = "FeedbackConfig";

        [Tooltip("The Google Apps Script web app URL (…/exec). Empty: feedback is saved locally only.")]
        public string endpointUrl = "";

        [Tooltip("Seconds a send may take before it is retried later.")]
        [Min(3)] public int timeoutSeconds = 20;

        public static FeedbackConfig Load() => Resources.Load<FeedbackConfig>(ResourcePath);
    }
}
