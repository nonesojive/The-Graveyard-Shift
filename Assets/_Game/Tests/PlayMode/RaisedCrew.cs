using System.Collections.Generic;
using GraveyardShift.Core.Stats;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Minions;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Minions for fixtures, now that Raise Dead is the only spawn (piece 2, Task 7; this replaces the nightly-crew switch).
    /// Call <see cref="Rise"/> after the night is ready: it raises minions through <see cref="MinionSpawner.RaiseAt"/>
    /// (the test seam: no climb-out, no cap, no grave used up), beside the yard's graves, the way the old nightly crew
    /// stood. It sets RaiseUntilClockOff first, so a duration end never ends a test's assertion early.
    /// </summary>
    public static class RaisedCrew
    {
        /// <summary>Every grave the generator laid is summoned in (the yard and any open district: the wave takes a few seconds).</summary>
        public static bool AllGravesSummoned()
        {
            foreach (var g in Object.FindFirstObjectByType<GraveyardGenerator>().Spawned) if (g != null && !g.IsDiggable) return false;
            return true;
        }

        /// <summary>The minions last until clock-off (RaiseUntilClockOff on). Idempotent. Call before raising.</summary>
        public static void LastTheNight(GameSession s)
        {
            if (s.Stats.Get(StatId.RaiseUntilClockOff) < 0.5f)
                s.Stats.AddModifier(new StatModifier(StatId.RaiseUntilClockOff, StatOp.Add, 1f, s));
        }

        /// <summary>
        /// Raises <paramref name="count"/> minions of <paramref name="role"/> round <paramref name="near"/> (1.5 m apart on
        /// a ring). Piece 4 (Task 9): the stations stand 30-100 m east of the yard's graves, so a station fixture raises its
        /// crew at its stations rather than paying the walk from the yard in every test.
        /// </summary>
        public static List<MinionBrain> RiseNear(MinionRole role, int count, Vector3 near)
        {
            var s = GameSession.Current;
            LastTheNight(s);
            var spawner = Object.FindFirstObjectByType<MinionSpawner>();
            var list = new List<MinionBrain>();
            for (int i = 0; i < count; i++)
            {
                float a = i * 2.39996f; // the golden angle: spots spread round the point
                var at = near + (i == 0 ? Vector3.zero : new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 1.5f);
                var m = spawner.RaiseAt(role, at);
                if (m != null) list.Add(m);
            }
            return list;
        }

        /// <summary>Raises <paramref name="count"/> minions of <paramref name="role"/>, one beside each grave in turn.</summary>
        public static List<MinionBrain> Rise(MinionRole role, int count)
        {
            var s = GameSession.Current;
            LastTheNight(s);
            var spawner = Object.FindFirstObjectByType<MinionSpawner>();
            var list = new List<MinionBrain>();
            var graves = Grave.All;
            for (int i = 0; i < count; i++)
            {
                var at = graves.Count > 0 ? graves[i % graves.Count].transform.position : Vector3.zero;
                var m = spawner.RaiseAt(role, at);
                if (m != null) list.Add(m);
            }
            return list;
        }
    }
}
