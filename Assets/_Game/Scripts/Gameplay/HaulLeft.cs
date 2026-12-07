namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// What is still to haul in overtime (final fix wave, 2026-11-20: the sim's player clocks off once the last hauls
    /// are a trickle, a real player had nothing to go on). Information only, read from the existing registries with no
    /// allocation; it changes no rule. Loot on the portal's base or drawn into it is not counted: it is safe already
    /// (<see cref="Portal.FlushOffered"/> pays it when the night ends).
    /// </summary>
    public readonly struct HaulLeft
    {
        /// <summary>Loose loot lying about, off the portal's base: someone still has to fetch it.</summary>
        public readonly int Lying;
        /// <summary>Carried (by you or a minion), in the air, or still to come out of a crafting station.</summary>
        public readonly int OnTheWay;

        public HaulLeft(int lying, int onTheWay) { Lying = lying; OnTheWay = onTheWay; }

        public bool Nothing => Lying == 0 && OnTheWay == 0;

        public static HaulLeft Count()
        {
            int lying = 0, onTheWay = 0;
            var portal = Portal.Active;
            var loose = LootPickup.Loose;
            for (int i = 0; i < loose.Count; i++)
            {
                var p = loose[i];
                if (p == null) continue;
                if (portal != null && portal.IsOnBase(p.transform.position)) continue; // the portal's already
                if (Carts.CartStop.InAnyBin(p.transform.position)) continue; // a ghost cart's (settled at clock-off)
                if (p.OnDepot) continue; // the depot's stock, put out for haulers (back in stock at clock-off)
                lying++;
            }
            onTheWay += LootPickup.FlyingCount;
            var stacks = CarryStack.All;
            for (int i = 0; i < stacks.Count; i++)
                if (stacks[i] != null) onTheWay += stacks[i].Count;
            // Every crafting station's outputs to come (piece 3): a timed one's jobs under way (and the jobs its stock can
            // still start while it starts them); a worked one's crafts under way and the ones its stock could start, while
            // someone can still work it (leaving would lose them at dawn without its keep node).
            var stations = Stations.Station.All;
            for (int i = 0; i < stations.Count; i++)
            {
                var st = stations[i];
                if (st == null || !st.Built || st.Core == null) continue;
                if (st.IsWorked && !st.IsWorkable) continue;
                onTheWay += st.Core.JobsToCome;
            }
            return new HaulLeft(lying, onTheWay);
        }

        /// <summary>The overtime HUD line, e.g. "3 lying · 5 on the way".</summary>
        public string Line() => Nothing
            ? Core.Localization.Loc.Get("hud.haul.none")
            : Core.Localization.Loc.Format("hud.haul.counts", ("lying", Lying), ("coming", OnTheWay));
    }
}
