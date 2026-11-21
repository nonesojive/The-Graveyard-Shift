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

        public struct Result
        {
            public int Sellable;         // nodes the edition sells
            public double WinMinute;     // -1 = no win in the run
            public int WinNight;         // 0 = none
            public int OwnedAtWin;
            public double EndMinute;     // minute every sellable node was owned; -1 = never
            public int EndNight;         // 0 = never
            public int LongestDry;       // longest run of nights with nothing bought, before the win (demo: before its end)
            public double OvertimeMinutes; // overtime summed up to the win (demo: its end; else the whole run)
            public double PowerLost;     // Power left lying (never hauled in time) up to the same point
            public double PowerEarned;   // lifetime Power at that point
            public int BusiestDay;       // most nodes bought on one day after night 3, up to the same point
            public int Night1Graves;     // graves dug on night 1
            public int Night1Crosses;    // wooden crosses broken on night 1
        }

        /// <summary>A night's minutes: the timer, then the overtime spent waiting for the last haul, then the day.</summary>
        public static double NightMinutes(ProgressionSim.NightResult r) => (r.NightSeconds + r.OvertimeSeconds + DayOverheadSeconds) / 60.0;

        public static Result Analyze(ProgressionSim sim, GameConfig config, bool demo)
        {
            var res = new Result { WinMinute = -1, EndMinute = -1 };
            foreach (var u in config.upgrades)
                if (u != null && sim.Upgrades.InEdition(u)) res.Sellable++;
            double minutes = 0;
            int dry = 0;
            bool won = false, ranOut = false;
            if (sim.Results.Count > 0) { res.Night1Graves = sim.Results[0].GravesDug; res.Night1Crosses = sim.Results[0].CrossesBroken; }
            foreach (var r in sim.Results)
            {
                if (!(demo ? ranOut : won))
                {
                    dry = r.Bought.Count == 0 ? dry + 1 : 0;
                    if (dry > res.LongestDry) res.LongestDry = dry;
                    res.OvertimeMinutes += r.OvertimeSeconds / 60.0;
                    res.PowerLost += r.PowerLost;
                    res.PowerEarned = r.LifetimePower;
                    if (r.Night > 3 && r.Bought.Count > res.BusiestDay) res.BusiestDay = r.Bought.Count;
                }
                minutes += NightMinutes(r);
                if (!won && r.LifetimePower >= config.winPowerThreshold)
                {
                    won = true; res.WinMinute = minutes; res.WinNight = r.Night; res.OwnedAtWin = r.Owned;
                }
                if (!ranOut && r.Owned >= res.Sellable) { ranOut = true; res.EndMinute = minutes; res.EndNight = r.Night; }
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
