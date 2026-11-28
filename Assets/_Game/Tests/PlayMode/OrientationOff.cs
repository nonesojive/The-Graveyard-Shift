using GraveyardShift.Gameplay;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The stair top's orientation countdown (owner's playtest, 2026-11-27: the whole night waits 3 s after nightfall)
    /// is off for the PlayMode tests (this namespace and below), so every test that does
    /// <c>yield return night.UntilNightReady()</c> gets a running timer and working minions at once, as before it.
    /// The tests about the countdown (<see cref="OrientationSceneTests"/>), the playtest bot and the late-game stress
    /// test turn it back on (<see cref="NightController.OrientationSeconds"/>) and put it back afterwards.
    /// Entering Play mode resets it to the game's 3 s, so the editor never keeps this.
    /// </summary>
    [SetUpFixture]
    public class OrientationOff
    {
        [OneTimeSetUp]
        public void Off() => NightController.OrientationSeconds = 0f;

        [OneTimeTearDown]
        public void Back() => NightController.OrientationSeconds = NightController.DefaultOrientationSeconds;
    }
}
