using GraveyardShift.Core.Localization;
using GraveyardShift.Gameplay.Player;
using UnityEngine;

namespace GraveyardShift.Gameplay.Localization
{
    /// <summary>Loads the language tables before the first scene: the saved choice, else Steam's, else the system's.</summary>
    public static class LocBoot
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            Loc.Init(new StreamingLocSource(), LanguagePick.Resolve(GameSettings.Language, Application.systemLanguage));
        }
    }
}
