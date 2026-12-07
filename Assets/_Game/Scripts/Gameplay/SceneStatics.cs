using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Smelting;
using GraveyardShift.UI;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// Resets every static that belongs to a scene (registries, pools, caches, scene events) so the Graveyard scene can
    /// be loaded again in one session (Return to Menu, then Continue). Each owner's <c>ResetStatics</c> already runs on
    /// Play entry (SubsystemRegistration); <see cref="GameSession"/> calls this first thing in <c>Awake</c>, which runs
    /// before any other script of the new scene (execution order -100), so nothing the new scene registers is cleared.
    /// It leaves out what belongs to the session, not the scene: <c>GameSettings</c>, <c>Edition</c> and the cursor lock.
    /// </summary>
    public static class SceneStatics
    {
        public static void ResetForNewScene()
        {
            Breakable.ResetStatics();
            CarryStack.ResetStatics();
            Grave.ResetStatics();
            GraveLayout.ResetStatics();
            GraveSummon.ResetStatics();
            LootCue.ResetStatics();
            LootLanding.ResetStatics();
            LootPickup.ResetStatics();
            Portal.ResetStatics();
            WorkRegistry.ResetStatics();
            MinionBrain.ResetStatics();
            Smelter.ResetStatics();
            Coffins.CoffinBench.ResetStatics();
            Stations.Station.ResetStatics();
            Carts.CartStop.ResetStatics();
            Carts.Depot.ResetStatics();
            OvertimePrompt.ResetStatics();
            GameSession.ResetEvents();
        }
    }
}
