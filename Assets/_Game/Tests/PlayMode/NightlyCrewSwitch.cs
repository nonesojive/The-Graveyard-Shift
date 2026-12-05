using GraveyardShift.Spike;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The powers spike keeps <see cref="NecroPowers.SuppressNightlyCrew"/> on in the game, so bought minions do not rise
    /// by themselves. Fixtures that test minions raised from the stat sheet (carpenters, haulers, the bench's crew) call
    /// <see cref="On"/> in SetUp and <see cref="Restore"/> in TearDown; the flag goes back to what it was.
    /// </summary>
    public static class NightlyCrewSwitch
    {
        static bool s_was;
        static bool s_held;

        public static void On()
        {
            if (!s_held) { s_was = NecroPowers.SuppressNightlyCrew; s_held = true; }
            NecroPowers.SuppressNightlyCrew = false;
        }

        public static void Restore()
        {
            if (!s_held) return;
            NecroPowers.SuppressNightlyCrew = s_was;
            s_held = false;
        }
    }
}
