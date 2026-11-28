using System.Collections.Generic;
using GraveyardShift.Data;

namespace GraveyardShift.Gameplay.Progression
{
    /// <summary>
    /// How a finished <see cref="ProgressionSim"/> run reads in minutes (balance pass, 2026-11-20). One definition,
    /// shared by the long-run tool (ProgressionSimMenu) and the pacing tests. The convention: a night costs its
    /// timer, plus its overtime (<see cref="ProgressionSim.NightResult.OvertimeSeconds"/>: waiting for the last loot
    /// that will be hauled, capped), plus <see cref="DayOverheadSeconds"/> (walk down, mailman, shop, walk up). The
    /// tool also reports a second clock with 3 s a purchase; the targets and tests use this one.
    /// </summary>
    public static class SimPacing
    {
        /// <summary>Seconds a day costs a real player on top of the night timer.</summary>
        public const float DayOverheadSeconds = 45f;

        /// <summary>
        /// The stair top's orientation countdown (owner's playtest, 2026-11-27): every counted night is held this long
        /// after nightfall before its timer runs (<c>NightController.DefaultOrientationSeconds</c>). Real time, no work.
        /// </summary>
        public const float OrientationSeconds = 3f;

        public struct Result
        {
            public int Sellable;         // nodes the edition sells
            public double WinMinute;     // -1 = no win in the run
            public int WinNight;         // 0 = none
            public int OwnedAtWin;
            public double EndMinute;     // minute every sellable node was owned; -1 = never
            public int EndNight;         // 0 = never
            public double AllOwnedMinute; // the same minute, named for the Coffin Contract's shape (win 0-30 min after it); -1 = never
            public List<string> UnownedAtWin; // sellable nodes still unowned on the win night (empty when all owned or no win)
            public int LongestDry;       // longest run of nights with nothing bought while something is left: before the win and before the whole tree (demo: its end)
            public double OvertimeMinutes; // overtime summed up to the win (demo: its end; else the whole run)
            public double PowerLost;     // Power left lying (never hauled in time) up to the same point
            public double PowerEarned;   // lifetime Power at that point
            public int BusiestDay;       // most nodes bought on one day after night 3, up to the same point
            public int Night1Graves;     // graves dug on night 1
            public int Night1Crosses;    // wooden crosses broken on night 1
        }

        /// <summary>A night's minutes: the orientation countdown, the timer, then the overtime spent waiting for the last haul, then the day.</summary>
        public static double NightMinutes(ProgressionSim.NightResult r) => (OrientationSeconds + r.NightSeconds + r.OvertimeSeconds + DayOverheadSeconds) / 60.0;

        public static Result Analyze(ProgressionSim sim, GameConfig config, bool demo)
        {
            var res = new Result { WinMinute = -1, EndMinute = -1, AllOwnedMinute = -1, UnownedAtWin = new List<string>() };
            // What is owned night by night, from the purchases (the sim's own state is the run's end, not the win's).
            var owned = new HashSet<string>();
            var sellable = new List<string>();
            foreach (var u in config.upgrades)
                if (u != null && sim.Upgrades.InEdition(u))
                {
                    res.Sellable++;
                    sellable.Add(u.name);
                }
            if (config.Apprenticeship != null) owned.Add(config.Apprenticeship.name);
            double minutes = 0;
            int dry = 0;
            bool won = false, ranOut = false;
            if (sim.Results.Count > 0) { res.Night1Graves = sim.Results[0].GravesDug; res.Night1Crosses = sim.Results[0].CrossesBroken; }
            foreach (var r in sim.Results)
            {
                // Dry nights count while there is still something to buy: before the win and before the whole tree is
                // owned (Coffin Contract: the win comes after the tree, and the nights between are the contract's end, not a drought).
                if (!won && !ranOut)
                {
                    dry = r.Bought.Count == 0 ? dry + 1 : 0;
                    if (dry > res.LongestDry) res.LongestDry = dry;
                }
                if (!(demo ? ranOut : won))
                {
                    res.OvertimeMinutes += r.OvertimeSeconds / 60.0;
                    res.PowerLost += r.PowerLost;
                    res.PowerEarned = r.LifetimePower;
                    if (r.Night > 3 && r.Bought.Count > res.BusiestDay) res.BusiestDay = r.Bought.Count;
                }
                minutes += NightMinutes(r);
                if (r.BoughtIds != null) foreach (var id in r.BoughtIds) owned.Add(id);
                if (!won && r.Contract >= config.contractTarget)
                {
                    won = true; res.WinMinute = minutes; res.WinNight = r.Night; res.OwnedAtWin = r.Owned;
                    foreach (var id in sellable) if (!owned.Contains(id)) res.UnownedAtWin.Add(id);
                }
                if (!ranOut && r.Owned >= res.Sellable) { ranOut = true; res.EndMinute = minutes; res.EndNight = r.Night; res.AllOwnedMinute = minutes; }
            }
            return res;
        }

        public static double Median(IList<double> values)
        {
            if (values.Count == 0) return 0;
            var v = new List<double>(values);
            v.Sort();
            int n = v.Count;
            return n % 2 == 1 ? v[n / 2] : (v[n / 2 - 1] + v[n / 2]) * 0.5;
        }
    }
}
