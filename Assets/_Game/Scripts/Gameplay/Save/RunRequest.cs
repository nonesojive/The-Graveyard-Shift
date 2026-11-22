using GraveyardShift.Core.Save;
using UnityEngine;

namespace GraveyardShift.Gameplay.Save
{
    /// <summary>
    /// How the next Graveyard scene load starts its run: the title sets it, <see cref="GameSession"/>'s Awake reads and
    /// clears it. With no request (the scene opened directly, every existing test) the run is a fresh one exactly as
    /// before: the scene's own seed (0 = random), nothing restored and nothing ever saved.
    /// </summary>
    public static class RunRequest
    {
        public enum Kind { None, New, Continue }

        public static Kind Pending;
        /// <summary>The save to continue (Continue only).</summary>
        public static SaveData Data;
        /// <summary>New only: the run seed, 0 = random (tests pass one so a run can be replayed).</summary>
        public static ulong NewSeed;
        /// <summary>New only: play the untimed Night 0 tutorial first (false = skip it).</summary>
        public static bool Onboard;

        /// <summary>A new shift: a fresh run, written to the save slot as soon as its first Day starts.</summary>
        public static void StartNew(ulong seed = 0, bool onboard = false)
        {
            Pending = Kind.New;
            Data = null;
            NewSeed = seed;
            Onboard = onboard;
        }

        /// <summary>Continue a saved run (from <see cref="SaveStore.TryRead"/>).</summary>
        public static void Continue(SaveData d)
        {
            Pending = d != null ? Kind.Continue : Kind.None;
            Data = d;
            NewSeed = 0;
            Onboard = false;
        }

        /// <summary>GameSession.Awake: what was asked for, and the request is cleared.</summary>
        internal static Kind Take(out SaveData data, out ulong newSeed, out bool onboard)
        {
            var k = Pending;
            data = Data;
            newSeed = NewSeed;
            onboard = Onboard;
            Clear();
            return k;
        }

        public static void Clear()
        {
            Pending = Kind.None;
            Data = null;
            NewSeed = 0;
            Onboard = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Clear();
    }
}
